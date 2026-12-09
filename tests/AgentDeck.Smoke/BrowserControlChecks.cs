using System.IO;
using System.Text.Json;
using AgentDeck;

internal static class BrowserControlChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }

    public static void Run()
    {
        var tools = BrowserDriver.Tools.Select(t => JsonSerializer.SerializeToElement(t).GetProperty("function").GetProperty("name").GetString()).ToArray();
        Require(new[] { "navigate", "click", "type", "scroll", "back", "forward", "list_tabs", "switch_tab", "screenshot", "read_page" }.All(tools.Contains),
            "Browser control exposes navigate, click, type, scroll, back, forward, tabs, screenshot and read_page");

        BrowserTool.Enabled = false; BrowserTool.Control = false;
        Require(!BrowserTool.ClaudeConfig.Contains(BrowserTool.Server) && !BrowserTool.CodexConfig.Contains(BrowserTool.Server), "Both browser switches off: agents get no Chrome tools (AgentDeck's own terminal and browser stay)");
        BrowserTool.Enabled = true;
        Require(BrowserTool.CodexConfig.Contains("--autoConnect") && !BrowserTool.CodexConfig.Contains("browserUrl"), "Chrome toggle alone keeps the read-only Chrome connection");
        BrowserTool.Enabled = false; BrowserTool.Control = true;
        using (var config = JsonDocument.Parse(BrowserTool.ClaudeConfig))
            Require(config.RootElement.GetProperty("mcpServers").GetProperty(BrowserTool.Server).GetProperty("args").EnumerateArray().Any(a => a.GetString() == "--browserUrl=" + BrowserDriver.Url),
                "Control switch points Claude Code at the in-app browser debugging port");
        Require(BrowserTool.CodexConfig.Contains("--browserUrl=" + BrowserDriver.Url) && BrowserTool.Active, "Control switch points Codex at the same in-app browser");
        BrowserTool.Control = false;

        // Tool loop: a scripted model opens a page, reads it, clicks the link, then answers. Each call is shown in chat.
        var model = new LocalModel("qwen3.5:4b", ["completion", "tools"]);
        BrowserDriver.Control = true; BrowserDriver.Open = () => throw new InvalidOperationException("unused");
        Require(LocalBrowser.Applies(model) && !LocalBrowser.Applies(new LocalModel("plain", ["completion"])), "Only tool-capable local models get the browser loop, and only when control is on");
        var script = new Queue<string>(["navigate", "read_page", "click", "done"]);
        var shown = new List<string>();
        var calls = new List<string>();
        Task<(JsonElement, int?, int?)> Chat(LocalModel m, IEnumerable<object> messages, object[] t, CancellationToken ct)
        {
            var next = script.Dequeue();
            var json = next == "done" ? """{"role":"assistant","content":"Clicked the More information link."}"""
                : "{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"function\":{\"name\":\"" + next + "\",\"arguments\":" + (next == "navigate" ? "{\"url\":\"example.com\"}" : next == "click" ? "{\"text\":\"More information\"}" : "{}") + "}}]}";
            return Task.FromResult((JsonDocument.Parse(json).RootElement.Clone(), (int?)10, (int?)5));
        }
        var result = LocalBrowser.RunAsync(model, "open example.com and click the More information link", shown.Add, Path.GetTempPath(), CancellationToken.None, Chat,
            (name, args, _) => { calls.Add(name + " " + args.GetRawText()); return Task.FromResult("ok"); }).GetAwaiter().GetResult();
        Require(string.Join(",", calls.Select(c => c.Split(' ')[0])) == "navigate,read_page,click" && result.Text.Contains("More information") && shown.Count == 3 && shown[0].Contains("[browser] navigate"),
            "Local model loop runs navigate, read_page, click, shows each call in chat and returns the answer");

        // The step cap stops a model that never finishes.
        script = new Queue<string>(Enumerable.Repeat("scroll", LocalBrowser.MaxSteps + 3));
        try { LocalBrowser.RunAsync(model, "loop", _ => { }, Path.GetTempPath(), CancellationToken.None, Chat, (_, _, _) => Task.FromResult("ok")).GetAwaiter().GetResult(); Require(false, "step cap"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("browser steps")) { Require(script.Count == 3, "Browser loop stops at the step cap"); }
        BrowserDriver.Control = false; BrowserDriver.Open = null;

        // Team projects: two PCs each write their own file in the shared folder and merge the other's by time, without duplicates.
        var shared = Path.Combine(Path.GetTempPath(), "deck-team-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(shared);
        var t0 = DateTimeOffset.Now;
        var mine = new List<Entry> { new("You", "from A", [], t0, Id: "a1", Origin: "pcA", Sender: "Trevor Rice") };
        TeamChat.Write(shared, "pcA", mine);
        TeamChat.Write(shared, "pcB", [new Entry("You", "from B", [], t0.AddSeconds(5), Id: "b1", Origin: "pcB", Sender: "Sam"), new Entry("Codex", "reply", [], t0.AddSeconds(9), Id: "b2", Origin: "pcB")]);
        Require(TeamChat.Merge(mine, TeamChat.ReadOthers(shared, "pcA")) && mine.Select(e => e.Id).SequenceEqual(["a1", "b1", "b2"]), "Team chat merges the other PC's messages in time order");
        Require(!TeamChat.Merge(mine, TeamChat.ReadOthers(shared, "pcA")) && Directory.GetFiles(TeamChat.Dir(shared), "chat-*.jsonl").Length == 2, "Merging again adds nothing and each PC keeps its own file");

        var requesterCopy = Path.Combine(shared, "requester");
        var workerCopy = Path.Combine(shared, "worker");
        const string requester = "0123abcd";
        const string worker = "4567efab";
        var job = TeamWorkers.Send(requesterCopy, requester, worker.ToUpperInvariant(), "Review this C# function.");
        var requesterFiles = Path.Combine(requesterCopy, "agentdeck-workers");
        var workerFiles = Path.Combine(workerCopy, "agentdeck-workers");
        Directory.CreateDirectory(workerFiles);
        var requestFile = $"request-{job.Id:N}.json";
        File.Copy(Path.Combine(requesterFiles, requestFile), Path.Combine(workerFiles, requestFile));
        File.WriteAllText(Path.Combine(workerFiles, "request-partial.json"), "{");
        Require(TeamWorkers.ReadRequests(workerCopy, worker).SequenceEqual([job]) &&
            TeamWorkers.ReadRequests(workerCopy, "aaaaaaaa").Length == 0 && TeamWorkers.Result(workerCopy, job) is null,
            "Team worker receives the exact prompt for its ID and ignores unrelated or incomplete requests");
        var rejected = false;
        try { TeamWorkers.Complete(workerCopy, job, "aaaaaaaa", "wrong worker"); }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected && TeamWorkers.Result(workerCopy, job) is null, "Team worker rejects completion by an unrelated worker");
        TeamWorkers.Complete(workerCopy, job, worker, "Use a guard clause.");
        var resultFile = $"result-{job.Id:N}.json";
        File.Copy(Path.Combine(workerFiles, resultFile), Path.Combine(requesterFiles, resultFile));
        Require(TeamWorkers.ReadRequests(requesterCopy, requester).SequenceEqual([job]) &&
            TeamWorkers.Result(requesterCopy, job) is { Text: "Use a guard clause.", Worker: worker },
            "Team worker result reaches the requester through a separate synced copy");

        // Updates: a clearly newer AgentDeck.exe in the source folder is offered; the running one and older ones are not.
        var repo = Path.Combine(Path.GetTempPath(), "deck-upd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(repo, "src", "AgentDeck"));
        File.WriteAllText(Path.Combine(repo, "src", "AgentDeck", "AgentDeck.csproj"), "");
        var oldExe = Path.Combine(repo, "artifacts", "desktop", "0.3.0", "AgentDeck.exe");
        var newExe = Path.Combine(repo, "artifacts", "desktop", "0.4.0", "AgentDeck.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(oldExe)!); Directory.CreateDirectory(Path.GetDirectoryName(newExe)!);
        File.WriteAllText(oldExe, "a"); File.WriteAllText(newExe, "b");
        File.SetLastWriteTimeUtc(oldExe, DateTime.UtcNow.AddHours(-2)); File.SetLastWriteTimeUtc(newExe, DateTime.UtcNow);
        Require(UpdateCheck.Newer(oldExe, null) == newExe && UpdateCheck.Newer(newExe, null) is null && UpdateCheck.Newer(oldExe, Path.Combine(repo, "missing")) is null, "Update check offers only a clearly newer build from the source folder");

        // Codex and Claude Code detection reads state folders without starting anything.
        var found = ExternalCli.Scan();
        Console.WriteLine("SCAN: " + string.Join(" | ", found.Select(f => f.Status)));
        Require(found.Length == 2 && found[0].Status.StartsWith("Codex") && found[1].Status.StartsWith("Claude Code"), "Scan reports Codex and Claude Code status");
        Require(found.All(f => f.Recent.All(s => s.Folder.Length > 0 && s.Title.Length > 0)), "Recent sessions carry a folder and a title");
    }
}
