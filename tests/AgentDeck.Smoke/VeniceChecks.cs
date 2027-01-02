using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using AgentDeck;

/// <summary>Venice API models: read from /models with the saved key, tools only where Venice says so, cloud-only (never in a local-only chat or
/// Going Dark). AGENTDECK_VENICE_LIVE=1 with VENICE_API_KEY set also lists the real models and asks one a question.</summary>
internal static class VeniceChecks
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }

    sealed class Fake(string body) : HttpMessageHandler
    {
        public string? Auth, Path;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Auth = request.Headers.Authorization?.ToString(); Path = request.RequestUri?.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    sealed class SearchReply(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Requests;
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent("""{"choices":[{"message":{"content":"Answer [source](https://example.org/)"}}]}""") };
        }
    }

    sealed class Exchange : HttpMessageHandler
    {
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"key":"sk-or-test"}""") };
        }
    }

    const string List = """
        {"data":[
          {"id":"venice-uncensored-1-2","type":"text","model_spec":{"availableContextTokens":128000,"capabilities":{"supportsFunctionCalling":true}}},
          {"id":"small-chat","type":"text","model_spec":{"availableContextTokens":32000,"capabilities":{"supportsFunctionCalling":false}}},
          {"id":"flux-dev","type":"image","model_spec":{}}]}
        """;

    public static async Task RunAsync()
    {
        var fake = new Fake(List);
        var models = await Venice.DiscoverAsync("test-key", CancellationToken.None, fake);
        var goal = "Find a forum that is good for talking about gardening";
        var needs = TaskNeeds.Analyze(goal, null, false);
        var calls = 0;
        using var session = new WorkspaceSession { Goal = goal, Needs = needs,
            Invoke = (_,_,_) => { calls++; return Task.FromResult("Performing security verification"); } };
        Require(VeniceSearch.Applies(models[0], session), "A forum recommendation uses native search");
        Require(VeniceSearch.Lookup("Search Reddit for houseplant tips", TaskNeeds.Analyze("Search Reddit for houseplant tips", null, false)), "Reddit search stays out of the browser");
        Require(!VeniceSearch.Lookup("Open a browser to Reddit", needs) && !VeniceSearch.Lookup("Search Reddit", needs with { Files=true }), "Interactive browsing and mixed work stay separate");
        var search = new SearchReply();
        var answer = await VeniceSearch.Run(models[0], session, CancellationToken.None, search);
        using var requestBody = JsonDocument.Parse(search.Body!);
        var parameters = requestBody.RootElement.GetProperty("venice_parameters");
        Require(parameters.GetProperty("enable_web_search").GetString()=="on" && parameters.GetProperty("enable_web_citations").GetBoolean() &&
            !parameters.GetProperty("enable_web_scraping").GetBoolean() && !requestBody.RootElement.TryGetProperty("tools",out _), "Request uses Venice search and citations without scraping or local tools");
        Require(calls == 0 && search.Requests == 1 && answer.Text.Contains("https://example.org/"), "One API request returns links with zero browser calls");
        var failed = new SearchReply(HttpStatusCode.TooManyRequests);
        try { await VeniceSearch.Run(models[0],session,CancellationToken.None,failed); throw new Exception("Expected rate limit"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("429")) { Require(failed.Requests == 1 && calls == 0, "Rate limit never opens the browser"); }
        session.Needs = needs with { Browser=true };
        var blocked = await session.CallAsync("browser_open", new(), CancellationToken.None);
        try { await session.CallAsync("web_read", new(), CancellationToken.None); throw new Exception("Expected browser block"); }
        catch (UnauthorizedAccessException) { Require(calls==1 && blocked.StartsWith("Error:"), "Site challenge blocks subsequent page requests"); }
        Require(MainWindow.VenicePrivacyNotice(models[0].Name, true)?.Contains("remote") == true,
            "A local-only chat explains the Venice restriction before model discovery errors");
        Require(MainWindow.VenicePrivacyNotice(models[0].Name, false) == null &&
            MainWindow.VenicePrivacyNotice("Ollama · local", true) == null,
            "Other chats and local picks are unaffected by the Venice privacy notice");
        Require(fake.Auth == "Bearer test-key" && fake.Path == "/api/v1/models?type=text", "Venice models are listed from /models with the saved key as a bearer token");
        Require(models.Length == 2 && models[0] is { Name: "Venice · venice-uncensored-1-2", Source: "venice", ContextTokens: 128000 } && models[0].Capabilities.Contains("tools")
            && !models[1].Capabilities.Contains("tools") && models.All(m => m.Server is { Profile: "Venice", Key: "test-key" } s && Venice.Hosted(s)),
            "Text models join the roster as Venice cloud models; tools only where Venice says the model calls functions; image models are left out");
        Require(LocalInference.ToolWindow(models[0]) == 128000 && LocalInference.ToolWindow(models[0] with { ContextTokens = 1_000_000 }) == 131072
            && LocalInference.ToolWindow(models[0] with { Server = new OpenAiServer("LM Studio", new Uri("http://127.0.0.1:1234/v1/"), "m") }) == 32768,
            "A Venice tool task uses the model's own context window up to 131072 tokens; servers on this PC keep the 32768 limit");
        Require((await Venice.DiscoverAsync(null, CancellationToken.None, fake)).Length == 0 && (await Venice.DiscoverAsync("k", CancellationToken.None, new Fake("not json"))).Length == 0,
            "No key or a bad answer means no Venice models, never an error");
        Require(!Venice.Hosted(new OpenAiServer("LM Studio", new Uri("http://127.0.0.1:1234/v1/"), "m")) && !Venice.Hosted(new OpenAiServer("x", new Uri("https://evil.example/v1/"), "m", "k")),
            "Only api.venice.ai with a key is treated as hosted; local servers keep their loopback rule");
        using (var or = System.Text.Json.JsonDocument.Parse("""{"data":[{"id":"amazon/ergo-1.0","context_length":1048576,"supported_parameters":["tools"]},{"id":"amazon/ergo-1.0:batch","supported_parameters":["tools"]},{"id":"~moonshotai/kimi-pro-latest","context_length":1048576,"supported_parameters":["tools","temperature"]},{"id":"some/random-model","supported_parameters":["tools"]}]}"""))
        {
            var routed = OpenRouter.Models(or.RootElement, "k");
            Require(routed.Length == 4 && routed[0] is { Name: "OpenRouter · amazon/ergo-1.0", Source: "openrouter", ContextTokens: 1048576 } && routed[1].Name == "OpenRouter · moonshotai/kimi-pro-latest"
                && routed.Any(m => m.Name == "OpenRouter · some/random-model") && routed.Any(m => m.Server?.Model == "amazon/ergo-1.0:batch")
                && routed.All(m => m.Capabilities.Contains("tools") && m.Server is { } s && OpenRouter.Hosted(s) && LocalServers.HostedApi(s) && s.Model.Length > 0),
                "OpenRouter brings in the full catalog as keyed cloud models, with curated picks first");

        // Sign in with OpenRouter: a fake browser follows the auth link to the localhost callback; the exchange must carry the verifier for the challenge.
        var exchange = new Exchange();
        string? challenge = null;
        using var signInLimit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var minted = await OpenRouter.SignInAsync(u =>
        {
            var q = System.Web.HttpUtility.ParseQueryString(u.Query);
            challenge = q["code_challenge"];
            _ = Task.Run(async () => { using var browser = new HttpClient(); await browser.GetStringAsync($"{q["callback_url"]}?code=abc123&state={q["state"]}"); });
        }, signInLimit.Token, exchange);
        using var sent = JsonDocument.Parse(exchange.Body!);
        var verifier = sent.RootElement.GetProperty("code_verifier").GetString()!;
        var expected = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Require(minted == "sk-or-test" && sent.RootElement.GetProperty("code").GetString() == "abc123" && expected == challenge,
            "Sign in with OpenRouter catches the localhost callback and trades the code with the matching PKCE verifier for a key");
        }
        Require(await RuntimeAttestation.LocalDispatchBlockerAsync(models[0], new Uri("http://127.0.0.1:11434/"), CancellationToken.None) is { } why && why.Contains("local only"),
            "A local-only chat (and Going Dark) never sends anything to Venice");

        if (Environment.GetEnvironmentVariable("AGENTDECK_VENICE_LIVE") == "1" && Environment.GetEnvironmentVariable(Venice.KeyName) is { Length: > 0 } key)
        {
            var live = await Venice.DiscoverAsync(key, CancellationToken.None);
            Require(live.Length > 0, $"LIVE: Venice listed {live.Length} text models");
            var model = live.FirstOrDefault(m => m.Name.Contains("uncensored")) ?? live[0];
            var reply = await LocalServers.RunAsync(model, "Reply with the single word: ready", [], _ => { }, CancellationToken.None, null);
            Require(reply.Text.Contains("ready", StringComparison.OrdinalIgnoreCase), $"LIVE: {model.Name} answered");

            // AgentDeck's real tool loop with a real PowerShell behind terminal_run. AGENTDECK_VENICE_MODELS picks the models (comma separated ids).
            var unfinished = new List<string>();
            foreach (var id in (Environment.GetEnvironmentVariable("AGENTDECK_VENICE_MODELS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                try { await TerminalTaskAsync(live.First(m => m.Name == "Venice · " + id)); }
                catch (Exception ex) { unfinished.Add(id); Console.WriteLine($"FAIL: LIVE {id}: {ex.GetType().Name}: {ex.Message}"); }
            Require(unfinished.Count == 0, "LIVE: every picked model finished the terminal task");
        }
    }

    static async Task TerminalTaskAsync(LocalModel model)
    {
        var folder = Directory.CreateTempSubdirectory("agentdeck-venice-").FullName;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var secret = Random.Shared.Next(100000, 999999).ToString();
        await File.WriteAllTextAsync(Path.Combine(folder, "input.txt"), secret);
        const string goal = "Use the terminal to run PowerShell commands. Read input.txt in the current folder, then write a file named output.txt that holds the number from input.txt plus 1. Then read output.txt back and tell me the number in it.";
        using var session = new WorkspaceSession { Needs = TaskNeeds.Analyze(goal, null, false), Root = folder, ProjectId = "general", Permission = "Ask", Goal = goal, Stop = limit.Token,
            Invoke = async (name, args, ct) =>
            {
                if (name != "terminal_run") return "Error: only terminal_run is wired in this check.";
                var start = new System.Diagnostics.ProcessStartInfo("powershell.exe") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-Command", args["command"]!.GetValue<string>() }) start.ArgumentList.Add(a);
                using var run = System.Diagnostics.Process.Start(start)!;
                var error = run.StandardError.ReadToEndAsync(ct);
                var text = await run.StandardOutput.ReadToEndAsync(ct) + await error;
                await run.WaitForExitAsync(ct);
                return $"{text}\nExit code {run.ExitCode}";
            } };
        Require(session.Allowed.Contains("terminal_run"), $"LIVE: {model.Name} is offered terminal_run");
        WorkspaceSession.Current.Value = session;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await LocalWorkspace.RunAsync(model, goal, [], _ => { }, limit.Token);
            var want = (int.Parse(secret) + 1).ToString();
            var made = Path.Combine(folder, "output.txt");
            Require(File.Exists(made) && (await File.ReadAllTextAsync(made)).Trim() == want && result.Text.Replace(",", "").Contains(want),
                $"LIVE: {model.Name} did a terminal task in {session.SuccessfulCalls} calls, {watch.Elapsed.TotalSeconds:0}s, {result.InputTokens} in / {result.OutputTokens} out");
        }
        finally { WorkspaceSession.Current.Value = null; Directory.Delete(folder, true); }
    }
}
