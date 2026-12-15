using System.IO;
using System.Text.Json;
using AgentDeck;

/// <summary>Review fixes that can be checked offline: team chat retries, mesh edit retention, capture redaction of the chat name.</summary>
internal static class ReviewPerfChecks
{
    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "AgentDeck-review", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // A half-synced chat file reports an incomplete read, so the poll keeps its old stamp and reads the file again.
            var team = Path.Combine(root, "team");
            var chat = Directory.CreateDirectory(TeamChat.Dir(team)).FullName;
            await File.WriteAllTextAsync(Path.Combine(chat, "chat-11111111.jsonl"), "{\"Id\":");
            TeamChat.ReadOthers(team, "22222222", out var whole);
            await File.WriteAllTextAsync(Path.Combine(chat, "chat-11111111.jsonl"), "");
            TeamChat.ReadOthers(team, "22222222", out var wholeAfter);
            Require(!whole && wholeAfter, "A chat file that fails to parse is reported, so the team stamp is not advanced past it");

            // A code result with edits outlives the week-long prune, with its request; a month later it goes.
            var workers = Directory.CreateDirectory(Path.Combine(team, "agentdeck-workers")).FullName;
            var id = Guid.NewGuid();
            var result = Path.Combine(workers, $"result-{id:N}.json");
            var request = Path.Combine(workers, $"code-{id:N}.json");
            await File.WriteAllTextAsync(result, JsonSerializer.Serialize(new TeamWorkResult(id, "abcdef12", "done", Edits: [new MeshEdit("a.cs", "x")])));
            await File.WriteAllTextAsync(request, "{}");
            void Age(int days) { foreach (var f in new[] { result, request }) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-days)); }
            Age(9);
            TeamWorkers.Prune(team, DateTime.UtcNow.AddDays(-7));
            var kept = File.Exists(result) && File.Exists(request);
            Age(31);
            TeamWorkers.Prune(team, DateTime.UtcNow.AddDays(-7));
            Require(kept && !File.Exists(result) && !File.Exists(request), "Unimported code edits survive the weekly prune and are cleared after 30 days");

            // The chat name is auto-set from the first message, so it is redacted in the title line and the file name too.
            var vault = Path.Combine(root, "vault");
            Directory.CreateDirectory(Path.Combine(vault, "raw"));
            const string key = "sk-ant-abcdefghijklmnopqrstuvwxyz0123";
            SecondBrainServices.Capture(vault, "c1", "my key " + key, [new Entry("You", "hello there", [], DateTimeOffset.Now)], null);
            var file = Directory.GetFiles(Path.Combine(vault, "raw", "agentdeck"))[0];
            Require(!Path.GetFileName(file).Contains("abcdef") && !(await File.ReadAllTextAsync(file)).Contains("sk-ant-abcdef"), "A key in the chat name stays out of raw/ titles and file names");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
