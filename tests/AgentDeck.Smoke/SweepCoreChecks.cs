using System.IO;
using AgentDeck;

/// <summary>Usage-limit handoff routing and activity log pruning. No network, no WPF window.</summary>
internal static class SweepCoreChecks
{
    public static Task RunAsync()
    {
        var before = RouteStats.Current;
        try
        {
            RouteStats.Current = new([]);
            var access = new WorkspaceAccess(Browser: true, Files: true, Terminal: true, Routines: true);
            var plain = TaskNeeds.Analyze("Say hello", null, false);
            var download = TaskNeeds.Analyze("Download the installer from https://example.com/setup.exe and tell me how big it is", null, false);
            var chat = new LocalModel("qwen-chat", ["completion"], Bytes: 2_000_000_000, Parameters: 9);
            var worker = new LocalModel("worker", ["completion", "tools"], Bytes: 9_000_000_000, Parameters: 14);
            var both = new Settings(ClaudePaused: false, CodexPaused: false, ClaudeCreditsOff: true);

            Require(MainWindow.LimitBackup(Agent.Codex, both with { Mode = "GPT only" }, new Roster(true, true, [worker]), plain, access, []) is null,
                "GPT only finds no backup when Codex runs out, so Claude is never used behind your back");
            Require(MainWindow.LimitBackup(Agent.Codex, both with { Mode = "Quality-first" }, new Roster(true, true, []), plain, access, []) is { Agent: Agent.Claude },
                "Smart routing hands a text task from Codex to Claude when Claude is on");
            Require(MainWindow.LimitBackup(Agent.Codex, both with { ClaudePaused = true }, new Roster(true, false, [chat]), download, access, []) is null,
                "A tool task is never handed to a local model that has no tools");
            Require(MainWindow.LimitBackup(Agent.Codex, both with { ClaudePaused = true }, new Roster(true, false, [chat, worker]), download, access, []) is { Agent: Agent.Ollama, Model.Id: "worker" },
                "A tool task goes to a local model that can call tools");
            Require(MainWindow.LimitBackup(Agent.Claude, both, new Roster(false, true, []), plain, access, []) is null,
                "Nothing left after the failed agent means no backup, not the failed agent again");
        }
        finally { RouteStats.Current = before; }

        var folder = Path.Combine(Path.GetTempPath(), "agentdeck-sweep-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var today = DateTime.Today;
            string Log(DateTime day) => Path.Combine(folder, $"activity-{day:yyyy-MM-dd}.log");
            foreach (var file in new[] { Log(today), Log(today.AddDays(-13)), Log(today.AddDays(-15)), Log(new DateTime(2020, 1, 1)), Path.Combine(folder, "activity-notes.log") })
                File.WriteAllText(file, "x");
            var removed = MainWindow.PruneActivityLogs(folder, today.AddDays(-14));
            Require(removed == 2 && !File.Exists(Log(today.AddDays(-15))) && !File.Exists(Log(new DateTime(2020, 1, 1))),
                "Activity logs older than 14 days are deleted");
            Require(File.Exists(Log(today)) && File.Exists(Log(today.AddDays(-13))) && File.Exists(Path.Combine(folder, "activity-notes.log")),
                "Recent logs and files without a date in the name are kept");
            Require(MainWindow.PruneActivityLogs(Path.Combine(folder, "missing"), today) == 0, "A missing data folder prunes nothing and does not throw");
        }
        finally { Directory.Delete(folder, true); }
        return Task.CompletedTask;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
