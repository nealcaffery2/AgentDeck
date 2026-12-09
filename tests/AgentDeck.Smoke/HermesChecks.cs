using AgentDeck;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;

internal static class HermesChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static async Task LiveAsync(MainWindow window, string folder)
    {
        if (Environment.GetEnvironmentVariable("AGENTDECK_LIVE_HERMES_SOURCE") is not { Length: > 0 } source || Environment.GetEnvironmentVariable("AGENTDECK_LIVE_HERMES_PYTHON") is not { Length: > 0 } python) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var originalHome = Environment.GetEnvironmentVariable("HERMES_HOME");
        WorkspaceSession? session = null;
        using (session = new WorkspaceSession { ToolPipe = (string)typeof(MainWindow).GetField("taskToolPipe", Flags)!.GetValue(window)!, Root = null, ProjectId = "general", AgentId = "hermes-live-fixture",
            Hermes = new HermesOptions(true, source, python, Environment.GetEnvironmentVariable("AGENTDECK_LIVE_HERMES_MODEL") ?? "huihuiqwenvl:latest"), HermesHome = Path.Combine(folder, "hermes-profile"),
            Needs = TaskNeeds.Analyze("List my routines", null, false), Stop = timeout.Token,
            Invoke = (name, args, ct) => (Task<string>)typeof(MainWindow).GetMethod("WorkspaceTool", Flags)!.Invoke(window, [name, args, session!, ct])! })
        {
            WorkspaceSession.Current.Value = session; typeof(MainWindow).GetField("workspaceSession", Flags)!.SetValue(window, session);
            try
            {
                var result = await HermesClient.RunAsync("Call AgentDeck's actual routine_list MCP tool now. Do not create or modify routines. Report the title of the saved routine, then stop. Do not describe an imagined tool call; execute the supplied tool.", _ => { }, timeout.Token);
                if (session.SuccessfulCalls < 1 || !result.Text.Contains("Check inventory", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Hermes did not execute the real routine list: " + result.Text);
                Console.WriteLine("PASS: Live upstream Hermes used an installed local model and the real authenticated AgentDeck MCP bridge to read saved routines");
                if (Environment.GetEnvironmentVariable("HERMES_HOME") != originalHome) throw new InvalidOperationException("Hermes changed the parent's profile environment.");
                Console.WriteLine("PASS: Hermes isolated profile and child-only environment preserve the owner's default Hermes state");
                using var plain = new WorkspaceSession { ToolPipe = session.ToolPipe, Root = null, ProjectId = "general", Hermes = session.Hermes, HermesHome = Path.Combine(folder, "hermes-plain-profile"),
                    Needs = TaskNeeds.Analyze("Translate hello into Spanish", null, false), Stop = timeout.Token, Invoke = (_, _, _) => throw new InvalidOperationException("A plain response must not execute tools.") };
                WorkspaceSession.Current.Value = plain; typeof(MainWindow).GetField("workspaceSession", Flags)!.SetValue(window, plain);
                var answer = await HermesClient.RunAsync("Translate hello into Spanish. Return only the translated word.", _ => { }, timeout.Token);
                if (!answer.Text.Contains("hola", StringComparison.OrdinalIgnoreCase) || plain.Calls != 0) throw new InvalidOperationException("Plain Hermes chat failed: " + answer.Text);
                Console.WriteLine("PASS: Live Hermes also answers ordinary text chats with no workspace tools exposed");
            }
            finally { typeof(MainWindow).GetField("workspaceSession", Flags)!.SetValue(window, null); WorkspaceSession.Current.Value = null; }
        }
    }
}
