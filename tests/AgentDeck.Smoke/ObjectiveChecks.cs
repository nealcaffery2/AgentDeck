using AgentDeck;

internal static class ObjectiveChecks
{
    private static readonly ObjectiveProvider[] Providers =
        [new(Agent.Codex, "Codex"), new(Agent.Claude, "Claude"), new(Agent.Ollama, "Qwen")];

    private const string Plan = """
        {"tasks":[
          {"id":"extract","title":"Extract","objective":"Extract facts","acceptance":"Extracts facts","dependsOn":[],"role":"routine"},
          {"id":"design","title":"Design","objective":"Design change","acceptance":"Includes design","dependsOn":[],"role":"implementation"},
          {"id":"check","title":"Check","objective":"Check both results","acceptance":"Uses both handoffs","dependsOn":["extract","design"],"role":"review"}
        ]}
        """;

    public static async Task RunAsync(string db, Action<bool, string> check, CancellationToken ct)
    {
        var gateA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gateB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reviews = 0;
        using var store = new DeckStore(db);
        void Save(ObjectiveRun r) => store.Save("test-objective", r);
        var result = await new ObjectiveWorkflow(Providers, "Automatic balanced", Dispatch, Save, []).RunAsync(
            new ObjectiveRun("test", "Design a bounded change based on extracted facts.", [], []), ct);

        check(result.Status == "Completed" && result.Answer == "Corrected answer", "Objective completed after independent review and correction (simulated)");
        check(result.Steps.All(s => s.Task.Status == "Done") && result.ReportedTokens > 0, "DAG outputs and measured usage were checkpointed");
        check(result.Events.Any(e => e.Stage == "Independent review" && e.Provider != result.Author), "Synthesis and independent reviewer used different providers");
        check(result.Events.Any(e => e.Stage == "design" && e.Provider == Agent.Codex && e.Detail.Contains("suspended")) &&
            result.Steps.Single(s => s.Task.Id == "design").Provider == Agent.Claude, "Rate-limited Codex fell back and independent Qwen completion survived");
        check(result.Calls == result.Events.Count(e => e.Detail.StartsWith("Selected")), "Calls reserved before dispatch");

        var cut = result with
        {
            Status = "Running", Answer = null, Author = null, Feedback = null, Events = [], Calls = 2, CorrectionRequested = false,
            Steps = result.Steps.Select(s => s.Task.Id == "check"
                ? s with { Task = s.Task with { Status = "Running", Result = null }, Attempts = 1 }
                : s).ToArray()
        };
        Save(cut);
        using var reopened = new DeckStore(db);
        var resume = reopened.Load<ObjectiveRun?>("test-objective", null)!;
        var restarted = await new ObjectiveWorkflow(Providers, "Automatic balanced", Dispatch, Save, []).RunAsync(resume, ct);
        check(restarted.Status == "Completed" && restarted.Events.All(e => e.Stage is not ("Plan" or "extract" or "design")),
            "Interrupted step resumed from reopened SQLite without repeating finished prerequisites");

        var exhausted = await new ObjectiveWorkflow(Providers, "Automatic balanced",
            (_, _, _, _) => throw new Exception("Provider should never be called"), _ => { }, []).RunAsync(
            new ObjectiveRun("budget", "Do work", [], [], Calls: ObjectiveWorkflow.MaxCalls), ct);
        check(exhausted.Status == "Failed" && exhausted.Feedback!.Contains("budget"), "Persisted call budget prevents dispatch");

        var cyclic = Plan.Replace("\"dependsOn\":[]", "\"dependsOn\":[\"check\"]");
        var invalid = await new ObjectiveWorkflow(Providers, "Automatic balanced", (_, _, _, _) =>
            Task.FromResult(new AgentResult(cyclic, 10, 1)), _ => { }, []).RunAsync(new ObjectiveRun("invalid", "Make a plan", [], []), ct);
        check(invalid.Status == "Failed" && invalid.Steps.Length == 0 && invalid.Calls == 3, "Invalid cyclic plans rejected across bounded provider fallback");

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ObjectiveRun? checkpoint = null;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new ObjectiveWorkflow(Providers, "Automatic balanced", async (_, _, _, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new AgentResult("", 0, 0);
        }, state => checkpoint = state, []).RunAsync(new ObjectiveRun("stop", "Cancel me", [], []), stop.Token);
        await started.Task.WaitAsync(ct);
        stop.Cancel();
        try { await stopped; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        check(checkpoint?.Status == "Interrupted" && checkpoint.Calls == 1, "Emergency stop drained provider and persisted interruption");

        var settings = new Settings(ClaudePaused: false, ClaudeCreditsOff: false, Mode: "Manual assignment",
            ManualAgent: Agent.Ollama);
        var (eligible, _) = MainWindow.SelectObjectiveProviders(settings,
            new Roster(true, true, [new LocalModel("qwen3.5:9b", ["completion"])]));
        check(eligible.Select(p => p.Agent).SequenceEqual([Agent.Ollama]), "Manual mode and Claude credits gate restrict provider selection");

        async Task<AgentResult> Dispatch(Agent provider, string prompt, object? schema, CancellationToken token)
        {
            if (prompt.StartsWith("Decompose"))
            {
                check(provider == Agent.Claude, "Claude selected for planning");
                return new AgentResult(Plan, 30, 10);
            }
            if (prompt.Contains("Task: Extract"))
            {
                check(provider == Agent.Ollama && schema is null, "Qwen selected for routine work");
                gateA.TrySetResult();
                await gateB.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                return new AgentResult("Extracted facts", 10, 4);
            }
            if (prompt.Contains("Task: Design"))
            {
                if (provider == Agent.Codex)
                {
                    gateB.TrySetResult();
                    await gateA.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
                    throw new InvalidOperationException("429 rate limit");
                }
                return new AgentResult("Completed design", 10, 6);
            }
            if (prompt.Contains("Task: Check"))
            {
                check(prompt.Contains("Extracted facts") && prompt.Contains("Completed design"), "Dependency handoffs reached downstream worker");
                return new AgentResult("Checked both results", 10, 3);
            }
            if (prompt.StartsWith("Independently"))
                return new AgentResult(++reviews == 1 ? "{\"accepted\":false,\"feedback\":\"Add missing caveat\"}"
                    : "{\"accepted\":true,\"feedback\":\"Good\"}", 15, 3);
            return new AgentResult(prompt.Contains("Add missing caveat") ? "Corrected answer" : "Draft answer", 10, 4);
        }
    }

    public static async Task RunLocalAsync(string directory, Action<bool, string> check, CancellationToken ct)
    {
        var model = (await OllamaClient.DiscoverAsync(ct)).Single(m => m.Name == "qwen3.5:9b");
        var objective = new ObjectiveRun("live-local",
            "Read this log: compile=ok, unit-test=failed, publish=skipped. Extract the failed stage and report its exact name unit-test.", [], []);
        var result = await new ObjectiveWorkflow([new(Agent.Ollama, model.Name)], "Local-first",
            (agent, prompt, schema, token) => Coordinator.ExecuteAsync(agent, model, "local", prompt, [], schema, directory,
                _ => { }, _ => { }, token), _ => { }, [], 1).RunAsync(objective, ct);
        check(result.Status == "Needs independent review" && result.Answer?.Contains("unit-test") == true &&
            result.Steps.All(s => s.Task.Status == "Done"), $"Live Qwen plan, tasks and synthesis ({result.Calls} calls, {result.ReportedTokens} tokens, {result.Status})");
    }
}
