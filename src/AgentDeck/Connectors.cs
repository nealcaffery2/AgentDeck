using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Connectors: hosted MCP servers that Codex and Claude get on every run. Keys are kept with Windows DPAPI
// (this user only) and reach the agent CLIs as environment variables of AgentDeck's process, never on a command line.
// SignIn: a hosted MCP endpoint that supports OAuth, so the user signs in in the browser instead of pasting a key.
internal sealed record ConnectorDef(string Id, string Name, string What, string KeyLabel, string? Url, string? Header, string? Prefix, string Signup, string Cost, string? SignIn = null);

// SignedIn: no key; the agent CLIs hold the OAuth token. Name: set for custom MCP servers the user adds by URL.
internal sealed record ConnectorState(string Id, bool On, string? Secret, string? Url = null, Dictionary<string, string>? Headers = null, bool SignedIn = false, string? Name = null);

internal static class Connectors
{
    public static readonly ConnectorDef[] All =
    [
        new("composio", "Composio", "1,000+ apps (Gmail, Slack, GitHub, Notion, Orgo cloud computers, ...) behind one MCP server. Agents send you a link the first time they need an account.",
            "Composio API key", null, null, null, "https://dashboard.composio.dev", "Free tier; paid plans from $29/mo", "https://connect.composio.dev/mcp"),
        new("agentmail", "AgentMail", "Real email inboxes for agents: send, receive and read mail.",
            "AgentMail API key", "https://mcp.agentmail.to/mcp", "x-api-key", "", "https://console.agentmail.to", "Free: 3 inboxes, 3,000 emails a month", "https://mcp.agentmail.to/mcp"),
        new("obsidian", "Obsidian", "Live vault search and edits through the Local REST API plugin (Obsidian must be open). The Library folder in Settings works without this.",
            "Local REST API key", "http://127.0.0.1:27123/mcp/", "Authorization", "Bearer ", "https://github.com/coddingtonbear/obsidian-local-rest-api", "Free"),
        new("agentphone", "AgentPhone", "Phone numbers, SMS and voice calls for agents (US and Canada). Every call and text asks you to confirm first.",
            "AgentPhone API key", "https://mcp.agentphone.ai/mcp", "Authorization", "Bearer ", "https://agentphone.ai", "Paid after $5 credit: $3/mo a number, 13c/min, 2c/SMS", "https://mcp.agentphone.ai/mcp"),
    ];

    public const string PhoneHarness = "phone-harness";

    public static string Env(string id, int index) => $"AGENTDECK_MCP_{id.ToUpperInvariant()}_{index}";

    public static string Protect(string text) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

    public static string Unprotect(string text) => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser));

    // The servers in use, with each header value already exported to an environment variable.
    public static List<(string Id, string Url, (string Name, string Env)[] Headers)> Active { get; private set; } = [];

    public static void Apply(IEnumerable<ConnectorState> states)
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.OfType<string>().Where(k => k.StartsWith("AGENTDECK_MCP_")))
            Environment.SetEnvironmentVariable(name, null);
        var active = new List<(string, string, (string, string)[])>();
        Custom.Clear();
        foreach (var state in states.Where(s => s.On))
        {
            var def = All.FirstOrDefault(d => d.Id == state.Id);
            if (state.Name is { } custom) Custom[state.Id] = custom;
            (string, string)[] headers;
            string? url;
            try
            {
                if (state.SignedIn)
                    (headers, url) = ([], def?.SignIn ?? state.Url);
                else if (state.Headers is { Count: > 0 } saved)
                    (headers, url) = (saved.Select(h => (h.Key, Unprotect(h.Value))).ToArray(), state.Url ?? def?.Url);
                else if (state.Secret is not null && def?.Header is { } header)
                    (headers, url) = ([(header, def.Prefix + Unprotect(state.Secret))], state.Url ?? def.Url);
                else if (state.Name is not null && state.Url is not null)
                    (headers, url) = ([], state.Url); // custom server with no auth, or OAuth handled by the CLIs
                else continue;
            }
            catch (CryptographicException) { continue; } // saved by another Windows user or machine
            if (url is null) continue;
            var exported = headers.Select((h, i) =>
            {
                Environment.SetEnvironmentVariable(Env(state.Id, i), h.Item2);
                return (h.Item1, Env(state.Id, i));
            }).ToArray();
            active.Add((state.Id, url, exported));
        }
        Active = active;
    }

    private static readonly Dictionary<string, string> Custom = [];

    public static string NameOf(string id) => All.FirstOrDefault(d => d.Id == id)?.Name ?? Custom.GetValueOrDefault(id) ?? id;

    public static string ClaudeServers => string.Concat(Active.Select(a =>
        $",\"{a.Id}\":{{\"type\":\"http\",\"url\":{JsonSerializer.Serialize(a.Url)}" +
        (a.Headers.Length == 0 ? "" : $",\"headers\":{{{string.Join(",", a.Headers.Select(h => $"{JsonSerializer.Serialize(h.Name)}:\"${{{h.Env}}}\""))}}}") + "}"));

    public static string ClaudeAllowed => string.Concat(Active.Select(a => ",mcp__" + a.Id));

    public static string CodexServers => string.Concat(Active.Select(a =>
        $", {a.Id} = {{ url = {JsonSerializer.Serialize(a.Url)}" +
        (a.Headers.Length == 0 ? "" : $", env_http_headers = {{ {string.Join(", ", a.Headers.Select(h => $"{JsonSerializer.Serialize(h.Name)} = \"{h.Env}\""))} }}") + ", startup_timeout_sec = 30 }"));

    // No-key sign-in: both CLIs run their own MCP OAuth flow in the browser and keep the token themselves.
    // Codex takes the server inline (-c), so its config file is untouched; Claude needs the server registered,
    // so it is added in local scope under AgentDeck's data folder, out of the user's own projects.
    public static async Task<string> SignInAsync(string id, string url, string dataFolder, CancellationToken ct)
    {
        var done = new List<string>();
        async Task<bool> Run(string exe, string cwd, params string[] args)
        {
            var start = new System.Diagnostics.ProcessStartInfo(exe) { WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) start.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(start)!;
            var output = p.StandardOutput.ReadToEndAsync(ct);
            var error = p.StandardError.ReadToEndAsync(ct);
            try { await p.WaitForExitAsync(ct); }
            catch (OperationCanceledException) { p.Kill(true); throw; }
            await Task.WhenAll(output, error);
            return p.ExitCode == 0;
        }
        if (ToolPath.Find("codex") is { } codex && await Run(codex, dataFolder, "mcp", "login", id, "-c", $"mcp_servers.{id}.url={JsonSerializer.Serialize(url)}"))
            done.Add("Codex");
        if (ToolPath.Find("claude") is { } claude)
        {
            await Run(claude, dataFolder, "mcp", "remove", "-s", "local", id);
            if (await Run(claude, dataFolder, "mcp", "add", "--transport", "http", "-s", "local", id, url) && await Run(claude, dataFolder, "mcp", "login", id))
                done.Add("Claude");
        }
        if (done.Count == 0) throw new InvalidOperationException("Sign-in did not finish. Check the browser tab, or paste a key instead.");
        return string.Join(" and ", done);
    }

    // Composio's app catalog (needs the API key) and a connect link for one app through the Tool Router session.
    public static async Task<List<(string Slug, string Name, string Description)>> ComposioSearchAsync(string apiKey, string query, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://backend.composio.dev/api/v3/toolkits?search={Uri.EscapeDataString(query)}&limit=12");
        request.Headers.Add("x-api-key", apiKey);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Composio search failed ({(int)response.StatusCode}).");
        var items = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?["items"] as JsonArray ?? [];
        return items.OfType<JsonObject>().Select(i => (i["slug"]?.ToString() ?? "", i["name"]?.ToString() ?? "", i["meta"]?["description"]?.ToString() ?? "")).Where(i => i.Item1.Length > 0).ToList();
    }

    public static async Task<string> ComposioLinkAsync(string apiKey, string toolkit, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        async Task<JsonNode?> Post(string url, string body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("x-api-key", apiKey);
            using var response = await http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Composio refused ({(int)response.StatusCode}).");
            return JsonNode.Parse(text);
        }
        var session = await Post("https://backend.composio.dev/api/v3.1/tool_router/session", """{"user_id":"agentdeck"}""");
        var id = session?["session_id"]?.ToString() ?? session?["id"]?.ToString() ?? session?["session"]?["id"]?.ToString()
            ?? throw new InvalidOperationException("Composio did not return a session.");
        var link = await Post($"https://backend.composio.dev/api/v3.1/tool_router/session/{id}/link", JsonSerializer.Serialize(new { toolkit }));
        return link?["redirect_url"]?.ToString() ?? link?["redirectUrl"]?.ToString() ?? throw new InvalidOperationException("Composio did not return a connect link.");
    }

    // Composio Tool Router: one session per AgentDeck user gives an MCP URL plus the headers to send with it.
    public static async Task<(string Url, Dictionary<string, string> Headers)> ComposioSessionAsync(string apiKey, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://backend.composio.dev/api/v3.1/tool_router/session")
        {
            Content = new StringContent("""{"user_id":"agentdeck"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-api-key", apiKey);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Composio refused the key ({(int)response.StatusCode}). Check it at dashboard.composio.dev.");
        var mcp = JsonNode.Parse(body)?["mcp"] ?? JsonNode.Parse(body)?["session"]?["mcp"];
        var url = mcp?["url"]?.GetValue<string>() ?? throw new InvalidOperationException("Composio did not return an MCP URL.");
        var headers = (mcp["headers"] as JsonObject)?.ToDictionary(h => h.Key, h => h.Value?.ToString() ?? "") ?? [];
        if (headers.Count == 0) headers["x-api-key"] = apiKey;
        return (url, headers);
    }

    public static bool OnPath(string tool) => ToolPath.Find(tool) is not null;
}
