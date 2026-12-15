using System.Collections.Concurrent;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentDeck;

// Sits between Claude Code or Codex and chrome-devtools-mcp. Same tools, same names. Two additions:
// {{vault:label.password}} in a tool call is replaced with the saved value if the selected Chrome page belongs to that login's site,
// and every reply has saved passwords scrubbed out, so the model never sees one.
internal static class BrowserProxy
{
    const string Package = "chrome-devtools-mcp@1.15.0";
    static readonly ConcurrentDictionary<string, TaskCompletionSource<JsonNode?>> Waiting = new();
    static int counter;

    // Default attaches to the user's own Chrome. AGENTDECK_BROWSER_URL points it at any Chrome started with a debugging port instead (the in-app browser, or a test profile).
    static string Connect => Environment.GetEnvironmentVariable("AGENTDECK_BROWSER_URL") is { Length: > 0 } url && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsLoopback
        ? "--browserUrl " + u.GetLeftPart(UriPartial.Authority) : "--autoConnect";

    public static async Task<int> RunAsync()
    {
        // Raw streams, not Console encodings: the desktop exe has no console, and setting an encoding on one throws.
        var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var child = Process.Start(new ProcessStartInfo("cmd", $"/c npx -y {Package} " + Connect)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false)
        }) ?? throw new InvalidOperationException("Could not start chrome-devtools-mcp.");
        var childIn = child.StandardInput;
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        var writeLock = new object();
        void ToChild(string line) { lock (childIn) { childIn.WriteLine(line); childIn.Flush(); } }
        void ToClient(string line) { lock (writeLock) { stdout.WriteLine(line); stdout.Flush(); } }

        // Child to client: route our own page lookups to their waiters, scrub everything else.
        var pump = Task.Run(async () =>
        {
            while (await child.StandardOutput.ReadLineAsync() is string line)
            {
                JsonNode? node = null;
                try { node = JsonNode.Parse(line); } catch (System.Text.Json.JsonException) { }
                if (node?["id"]?.GetValue<object>()?.ToString() is string id && Waiting.TryRemove(id, out var waiter)) { waiter.TrySetResult(node); continue; }
                ToClient(node is null ? line : Scrub(node).ToJsonString());
            }
        });

        void Refuse(JsonNode? request, string why) => ToClient(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = request?["id"]?.DeepClone(),
            ["result"] = new JsonObject { ["isError"] = true, ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = why } } }
        }.ToJsonString());

        while (stdin.ReadLine() is string input)
        {
            if (string.IsNullOrWhiteSpace(input)) continue;
            JsonNode? request = null;
            try { request = JsonNode.Parse(input); } catch (System.Text.Json.JsonException) { }
            var call = request?["method"]?.GetValue<string>() == "tools/call";
            if (call && NavigationRefusal(request!["params"]?["name"]?.GetValue<string>() ?? "", request["params"]?["arguments"]) is { } refused) { Refuse(request, refused); continue; }
            if (!call || !Vault.HasPlaceholder(input)) { ToChild(input); continue; }
            try
            {
                // A script or navigation tool could hand the real value straight back (or to another site), so only typing tools get one.
                var tool = request!["params"]?["name"]?.GetValue<string>() ?? "";
                if (!FillTool(tool)) throw new InvalidOperationException($"Saved logins can only be typed into a page (fill, fill_form or type_text), not passed to '{tool}'.");
                var host = await SelectedHostAsync(ToChild);
                using var store = OpenStore();
                var entries = Vault.Load(store);
                void Audit(VaultAudit a) { try { store.Append("vault-audit", a); } catch (Exception) { } }
                Rewrite(request["params"]?["arguments"], text => Vault.Resolve(text, entries, host, Audit));
                // Ask again right before typing: a navigation during the lookup would otherwise get the value. chrome-devtools-mcp's fill
                // cannot check the host itself, so this narrows the gap to one round trip.
                if (await SelectedHostAsync(ToChild) != host) throw new InvalidOperationException("Refused: the page in Chrome changed while the login was looked up, so nothing was typed.");
                ToChild(request.ToJsonString());
            }
            catch (InvalidOperationException ex)
            {
                Refuse(request, ex.Message); // without touching the browser: the model sees why, never a secret
            }
        }
        try { childIn.Close(); child.WaitForExit(3000); } catch (Exception) { }
        await Task.WhenAny(pump, Task.Delay(1000));
        return 0;
    }

    /// <summary>Why a page-opening call is refused, or null. Only http and https: file:// and the like would let a snapshot read local
    /// files that file_read guards, and an init script is code the tool list never allows.</summary>
    internal static string? NavigationRefusal(string tool, JsonNode? args)
    {
        if (tool is not ("navigate_page" or "new_page")) return null;
        if (args?["initScript"] is { } script && script.ToString().Length > 0) return $"Refused: '{tool}' cannot run an init script.";
        if (args?["url"] is not { } raw) return null; // back, forward and reload carry no URL
        var url = raw.GetValueKind() == System.Text.Json.JsonValueKind.String ? raw.GetValue<string>().Trim() : "";
        return url == "about:blank" || Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? null
            : $"Refused: '{tool}' only opens http or https pages.";
    }

    internal static bool FillTool(string name) => name is "fill" or "fill_form" || name.StartsWith("type", StringComparison.Ordinal);

    static DeckStore OpenStore()
    {
        var data = Environment.GetEnvironmentVariable("AGENTDECK_DATA") is { Length: > 0 } custom ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck");
        Directory.CreateDirectory(data);
        return new DeckStore(Path.Combine(data, "agentdeck.db"));
    }

    // The proxy asks Chrome itself which page is selected, so the model cannot claim a site it is not on. Null when unsure: the caller then refuses.
    static async Task<string?> SelectedHostAsync(Action<string> toChild)
    {
        var id = "av-" + Interlocked.Increment(ref counter);
        var waiter = Waiting[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        toChild(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = "list_pages", ["arguments"] = new JsonObject() } }.ToJsonString());
        var done = await Task.WhenAny(waiter.Task, Task.Delay(8000));
        Waiting.TryRemove(id, out _);
        if (done != waiter.Task) return null;
        var text = string.Join("\n", (waiter.Task.Result?["result"]?["content"] as JsonArray ?? []).Select(c => c?["text"]?.GetValue<string>() ?? ""));
        return SelectedHost(text);
    }

    // ponytail: assumes list_pages marks the active page with "selected" on its line. If that format changes this returns null and every fill is refused (fails closed).
    internal static string? SelectedHost(string listPages)
    {
        // The marker must be outside the URL: a background tab at https://site/?selectedTab=1 is not the selected page.
        var line = listPages.Split('\n').FirstOrDefault(l => Regex.Replace(l, @"https?://[^\s\]\)]+", "").Contains("selected", StringComparison.OrdinalIgnoreCase));
        var url = line is null ? null : Regex.Match(line, @"https?://[^\s\]\)]+").Value;
        // https (or this PC) only: a saved login never goes to a page anyone on the network can read or rewrite.
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && Vault.SecurePage(uri) ? uri.Host : null;
    }

    static void Rewrite(JsonNode? node, Func<string, string> replace)
    {
        if (node is JsonObject o) foreach (var key in o.Select(p => p.Key).ToList()) o[key] = Walk(o[key], replace);
        else if (node is JsonArray a) for (var i = 0; i < a.Count; i++) a[i] = Walk(a[i], replace);
    }

    static JsonNode? Walk(JsonNode? node, Func<string, string> replace)
    {
        if (node is JsonValue v && v.TryGetValue<string>(out var s)) return JsonValue.Create(Vault.HasPlaceholder(s) ? replace(s) : s);
        Rewrite(node, replace);
        return node;
    }

    static JsonNode Scrub(JsonNode node)
    {
        string[] secrets;
        try
        {
            using var store = OpenStore();
            secrets = [.. Vault.Secrets(store), .. Vault.LoadKeys(store).Select(k => Vault.Unprotect(k.Secret))];
        }
        catch (Exception) { return node; }
        if (secrets.Length == 0) return node;
        void Go(JsonNode? n)
        {
            if (n is JsonObject o) foreach (var key in o.Select(p => p.Key).ToList())
            {
                if (o[key] is JsonValue v && v.TryGetValue<string>(out var s)) o[key] = Vault.Scrub(s, secrets); else Go(o[key]);
            }
            else if (n is JsonArray a) for (var i = 0; i < a.Count; i++)
            {
                if (a[i] is JsonValue v && v.TryGetValue<string>(out var s)) a[i] = Vault.Scrub(s, secrets); else Go(a[i]);
            }
        }
        Go(node);
        return node;
    }
}
