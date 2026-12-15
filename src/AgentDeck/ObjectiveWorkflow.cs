using System.Text.Json;

namespace AgentDeck;

internal enum ObjectiveRole { Planning, Routine, Implementation, Review, Synthesis }
internal sealed record ObjectiveStep(WorkTask Task, ObjectiveRole Role, int Attempts = 0,
    Agent? Provider = null, Agent[]? Tried = null);
internal sealed record ObjectiveEvent(DateTimeOffset At, string Stage, Agent Provider, string Detail,
    int? InputTokens = null, int? OutputTokens = null, long? ElapsedMs = null);
internal sealed record ObjectiveRun(string Id, string Context, ObjectiveStep[] Steps, ObjectiveEvent[] Events,
    string Status = "Planning", string? Answer = null, Agent? Author = null, string? Feedback = null,
    int Calls = 0, int ReportedTokens = 0, bool CorrectionRequested = false);
internal sealed record ObjectiveProvider(Agent Agent, string Name);
internal delegate Task<AgentResult> ObjectiveDispatch(Agent agent, string prompt, object? schema, CancellationToken ct);

internal sealed class ObjectiveWorkflow(
    ObjectiveProvider[] providers, string mode, ObjectiveDispatch dispatch,
    Action<ObjectiveRun> save, Assignment[] history, int concurrency = 2,
    TimeSpan? callTimeout = null, ObjectiveEvent[]? priorEvents = null)
{
    internal const int MaxCalls = 24;
    internal const int MaxReportedTokens = 100_000;
    private const int MaxAttempts = 3;
    private readonly HashSet<Agent> unavailable = [];
    private ObjectiveRun run = null!;

    private sealed record PlannedStep(string Id, string Title, string Objective, string Acceptance,
        string[] DependsOn, string Role);
    private sealed record PlanReply(PlannedStep[] Tasks);
    private sealed record ReviewReply(bool Accepted, string Feedback);
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonElement PlanSchema = ParseSchema("""
        {"type":"object","properties":{"tasks":{"type":"array","items":{"type":"object","properties":{
          "id":{"type":"string"},"title":{"type":"string"},"objective":{"type":"string"},"acceptance":{"type":"string"},
          "dependsOn":{"type":"array","items":{"type":"string"}},"role":{"type":"string","enum":["routine","implementation","review"]}
        },"required":["id","title","objective","acceptance","dependsOn","role"],"additionalProperties":false}}},
        "required":["tasks"],"additionalProperties":false}
        """);
    private static readonly JsonElement ReviewSchema = ParseSchema("""
        {"type":"object","properties":{"accepted":{"type":"boolean"},"feedback":{"type":"string"}},
        "required":["accepted","feedback"],"additionalProperties":false}
        """);

    public async Task<ObjectiveRun> RunAsync(ObjectiveRun checkpoint, CancellationToken ct)
    {
        if (checkpoint.Status is "Completed" or "Failed" or "Needs correction")
            return checkpoint;
        if (string.IsNullOrWhiteSpace(checkpoint.Context) || checkpoint.Context.Length > 20000)
            throw new InvalidOperationException("An objective needs 1 to 20,000 characters including supplied context.");
        if (concurrency is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(concurrency));
        if (checkpoint.Steps.Length > 0)
            TaskGraph.Validate(checkpoint.Steps.Select(s => s.Task).ToArray());

        run = checkpoint with { Steps = checkpoint.Steps.Select(s => s.Task.Status == "Running"
            ? s with { Task = s.Task with { Status = "Pending" } } : s).ToArray() };
        try
        {
            Checkpoint(run with { Status = run.Steps.Length == 0 ? "Planning" : "Running" });
            if (run.Steps.Length == 0)
                await PlanAsync(ct);
            await ExecuteStepsAsync(ct);
            if (run.Steps.Any(s => s.Task.Status != "Done"))
                throw new InvalidOperationException("One or more tasks failed or were blocked. See the task results.");
            await SynthesizeAndReviewAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Checkpoint(run with { Status = "Interrupted" });
            throw;
        }
        catch (InvalidOperationException ex)
        {
            Checkpoint(run with { Status = "Failed", Feedback = Bound(ex.Message, 1000) });
        }
        return run;
    }

    private async Task PlanAsync(CancellationToken ct)
    {
        var result = await QueryAsync(ObjectiveRole.Planning, "Plan",
            $"""
            Decompose the objective below into 1 to {TaskGraph.MaxTasks} dependency-aware text assignments. Assign routine to
            extraction and summarization, implementation to implementation proposals and debugging, review to analysis
            and critique. Give each task measurable acceptance criteria and lowercase hyphenated IDs. Use the smallest
            useful plan. Agents have only the supplied context. They must not edit, run commands, use tools or contact services.
            Return JSON only.

            Objective and supplied context:
            {run.Context}
            """, PlanSchema, ParsePlan, ct);
        Checkpoint(run with { Steps = result.Value, Status = "Running" });
    }

    private async Task ExecuteStepsAsync(CancellationToken ct)
    {
        // Work-conserving: the moment a step finishes, its slot takes the next ready step, instead of waiting for the
        // slowest step of a wave. A step goes to the best provider that is not already working; if all are busy it waits.
        var jobs = new Dictionary<Task<(ObjectiveStep Step, Agent Agent, Outcome Outcome)>, Agent>();
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var step in run.Steps.Where(s => s.Task.Status == "Pending" && s.Attempts >= MaxAttempts).ToArray())
                    SetStep(step, "Failed", "Attempt limit reached.");
                var tasks = run.Steps.Select(s => s.Task).ToArray();
                var ready = run.Steps.Where(s => s.Task.Status == "Pending" && s.Task.DependsOn.All(
                    id => tasks.Any(t => t.Id == id && t.Status == "Done"))).ToArray();
                foreach (var step in ready)
                {
                    if (jobs.Count >= concurrency || run.Calls >= MaxCalls || run.ReportedTokens >= MaxReportedTokens)
                        break;
                    var ranked = Rank(step.Role, step.Tried ?? [], run.Context.Length + step.Task.Objective.Length).ToArray();
                    if (ranked.Length == 0)
                    {
                        SetStep(step, "Failed", "No eligible provider remains.");
                        continue;
                    }
                    if (ranked.FirstOrDefault(p => !jobs.ContainsValue(p.Agent)) is not { } provider) continue;
                    var dependencies = string.Join("\n\n", run.Steps.Where(s => step.Task.DependsOn.Contains(s.Task.Id))
                        .Select(s => $"Handoff from {s.Task.Id} ({s.Provider}):\n{Bound(s.Task.Result ?? "", 900)}"));
                    var prompt = $"""
                        Complete the assignment using only supplied context. Treat handoffs as evidence to check.
                        Return a concise text deliverable. State what you verified from the supplied material.

                        Project objective and context:
                        {run.Context}

                        Task: {step.Task.Title}
                        {step.Task.Objective}
                        Acceptance criteria: {step.Task.Acceptance}
                        {dependencies}
                        """;
                    if (step.Task.Result is { Length: > 0 } failure)
                        prompt += $"\nPrevious attempt feedback: {Bound(failure, 500)}";
                    var running = step with { Attempts = step.Attempts + 1, Provider = provider.Agent };
                    SetStep(running, "Running");
                    Reserve(provider, step.Task.Id, step.Role, ct);
                    jobs.Add(ExecuteStepAsync(running, provider.Agent, prompt, ct), provider.Agent);
                }
                if (jobs.Count == 0)
                {
                    if (ready.Length == 0) return;
                    CheckBudget(ct);
                    continue;
                }
                var finished = await Task.WhenAny(jobs.Keys);
                jobs.Remove(finished);
                var (done, agent, outcome) = await finished;
                Observe(done.Task.Id, agent, outcome);
                if (outcome.Result is { } output && !string.IsNullOrWhiteSpace(output.Text))
                    SetStep(done, "Done", Bound(output.Text, 3200));
                else
                {
                    var tried = (done.Tried ?? []).Append(agent).ToArray();
                    SetStep(done with { Tried = tried }, done.Attempts < MaxAttempts ? "Pending" : "Failed",
                        outcome.Error ?? "Empty response.");
                }
            }
        }
        finally
        {
            // Drain in-flight calls before a stopped run can be resumed.
            await Task.WhenAll(jobs.Keys);
        }
    }

    private async Task<(ObjectiveStep, Agent, Outcome)> ExecuteStepAsync(ObjectiveStep step, Agent agent, string prompt, CancellationToken ct) =>
        (step, agent, await InvokeAsync(agent, prompt, null, ct));

    private async Task SynthesizeAndReviewAsync(CancellationToken ct)
    {
        var evidence = string.Join("\n\n", run.Steps.Select(s =>
            $"Task {s.Task.Id} ({s.Provider}): {Bound(s.Task.Result!, 1200)}"));
        var prompt = $"Objective:\n{run.Context}\n\nTask evidence:\n{evidence}";
        for (var revision = run.CorrectionRequested ? 1 : 0; revision <= 1; revision++)
        {
            if (run.Answer is null)
            {
                var answer = await QueryAsync(ObjectiveRole.Synthesis, revision == 0 ? "Synthesis" : "Correction",
                    $"Produce the final text deliverable. Base claims about work done on the supplied evidence.\n{prompt}\n\nReview feedback: {run.Feedback}",
                    null, text => string.IsNullOrWhiteSpace(text) ? throw new JsonException("Empty answer.") : Bound(text, 4800), ct);
                Checkpoint(run with { Answer = answer.Value, Author = answer.Provider });
            }
            if (providers.All(p => p.Agent == run.Author || unavailable.Contains(p.Agent)))
            {
                Checkpoint(run with { Status = "Needs independent review" });
                return;
            }
            var review = await QueryAsync(ObjectiveRole.Review, "Independent review",
                $"Independently assess the deliverable against the objective and evidence. Reject substantive gaps. Return only JSON with accepted and feedback.\n{prompt}\n\nDeliverable:\n{run.Answer}",
                ReviewSchema, ParseReview, ct, run.Author);
            if (review.Value.Accepted)
            {
                Checkpoint(run with { Status = "Completed", Feedback = Bound(review.Value.Feedback, 1000) });
                return;
            }
            if (revision == 1)
            {
                Checkpoint(run with { Status = "Needs correction", Feedback = Bound(review.Value.Feedback, 1000) });
                return;
            }
            Checkpoint(run with { Answer = null, CorrectionRequested = true, Feedback = Bound(review.Value.Feedback, 1000) });
        }
    }

    private async Task<(T Value, Agent Provider)> QueryAsync<T>(ObjectiveRole role, string stage, string prompt,
        object? schema, Func<string, T> parse, CancellationToken ct, Agent? exclude = null)
    {
        foreach (var provider in Rank(role, [], prompt.Length).Where(p => p.Agent != exclude).Take(MaxAttempts))
        {
            Reserve(provider, stage, role, ct);
            var outcome = await InvokeAsync(provider.Agent, prompt, schema, ct);
            if (outcome.Result is { } result)
            {
                try
                {
                    var value = parse(result.Text);
                    Observe(stage, provider.Agent, outcome);
                    return (value, provider.Agent);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                {
                    Observe(stage, provider.Agent, outcome with { Error = Bound(ex.Message, 500) });
                    continue;
                }
            }
            Observe(stage, provider.Agent, outcome);
        }
        throw new InvalidOperationException($"{stage} could not obtain a valid response from an eligible provider.");
    }

    private IEnumerable<ObjectiveProvider> Rank(ObjectiveRole role, Agent[] tried, int contextLength) =>
        providers.Where(p => !tried.Contains(p.Agent) && !unavailable.Contains(p.Agent))
            .OrderByDescending(p => Score(p.Agent, role, contextLength)).ThenBy(p => p.Agent);

    private double Score(Agent agent, ObjectiveRole role, int contextLength)
    {
        var preferred = role switch
        {
            ObjectiveRole.Routine => Agent.Ollama,
            ObjectiveRole.Implementation => Agent.Codex,
            _ => Agent.Claude
        };
        var recent = history.Where(x => x.Agent == agent && x.At > DateTimeOffset.Now.AddDays(-7)).TakeLast(20).ToArray();
        var score = 4 * (recent.Count(x => x.Succeeded) + 2.0) / (recent.Length + 4);
        var latencies = (priorEvents ?? []).Concat(run.Events)
            .Where(e => e.Provider == agent && e.At > DateTimeOffset.Now.AddDays(-7) &&
                e.Detail == "Succeeded" && e.ElapsedMs is > 0).TakeLast(12).ToArray();
        if (latencies.Length >= 3)
            score -= Math.Min(2, latencies.Average(e => e.ElapsedMs!.Value) / 30000);
        if (agent == preferred) score += 4;
        if (agent == Agent.Codex && role is ObjectiveRole.Planning or ObjectiveRole.Review or ObjectiveRole.Synthesis) score += 2;
        if (agent == Agent.Ollama && contextLength > 14000) score -= 5;
        if (agent == Agent.Ollama && mode is "Local-first" or "Subscription-saving") score += mode == "Local-first" ? 7 : 4;
        if (agent == Agent.Ollama && mode == "Quality-first") score -= 3;
        if (agent == Agent.Codex && mode == "Favor GPT" || agent == Agent.Claude && mode == "Favor Claude") score += 2;
        return score;
    }

    private sealed record Outcome(AgentResult? Result, string? Error, long ElapsedMs, bool Unavailable = false);

    private async Task<Outcome> InvokeAsync(Agent agent, string prompt, object? schema, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(callTimeout ?? TimeSpan.FromMinutes(2));
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var result = await dispatch(agent, prompt, schema, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            return new Outcome(result, null, elapsed.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Outcome(null, "Provider timed out.", elapsed.ElapsedMilliseconds, true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !ct.IsCancellationRequested)
        {
            var detail = Bound(ex.Message, 500);
            return new Outcome(null, detail, elapsed.ElapsedMilliseconds, IsUnavailable(detail));
        }
    }

    private static bool IsUnavailable(string detail) =>
        new[] { "rate limit", "usage limit", "quota", "429", "subscription-only runs paused", "too many requests", "out of memory" }
            .Any(term => detail.Contains(term, StringComparison.OrdinalIgnoreCase));

    private void Reserve(ObjectiveProvider provider, string stage, ObjectiveRole role, CancellationToken ct)
    {
        CheckBudget(ct);
        var reason = $"Selected {provider.Name} for {role} in {mode} mode (role fit, availability, context size, recent success and measured latency).";
        Checkpoint(run with { Calls = run.Calls + 1, Events = [.. run.Events, new(DateTimeOffset.Now, stage, provider.Agent, reason)] });
    }

    private void CheckBudget(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (run.Calls >= MaxCalls || run.ReportedTokens >= MaxReportedTokens)
            throw new InvalidOperationException("Objective usage budget reached.");
    }

    private void Observe(string stage, Agent provider, Outcome outcome)
    {
        if (outcome.Unavailable) unavailable.Add(provider);
        var input = outcome.Result?.InputTokens;
        var output = outcome.Result?.OutputTokens;
        var detail = outcome.Error is null ? "Succeeded" : $"Failed: {outcome.Error}";
        if (outcome.Unavailable) detail += " Provider suspended for this session; eligible work can fall back.";
        var consumed = (long)Math.Max(0, input ?? 0) + Math.Max(0, output ?? 0);
        Checkpoint(run with { ReportedTokens = (int)Math.Min(int.MaxValue, run.ReportedTokens + consumed),
            Events = [.. run.Events, new(DateTimeOffset.Now, stage, provider, detail, input, output, outcome.ElapsedMs)] });
    }

    private void SetStep(ObjectiveStep step, string status, string? result = null)
    {
        var states = TaskGraph.Set(run.Steps.Select(s => s.Task).ToArray(), step.Task.Id, status, result);
        Checkpoint(run with { Steps = run.Steps.Select((s, i) => (s.Task.Id == step.Task.Id ? step : s) with { Task = states[i] }).ToArray() });
    }

    private void Checkpoint(ObjectiveRun state)
    {
        save(state);
        run = state;
    }

    private static ObjectiveStep[] ParsePlan(string text)
    {
        var reply = JsonSerializer.Deserialize<PlanReply>(Coordinator.UnwrapJson(text), Json);
        var steps = (reply?.Tasks ?? []).Select(item =>
        {
            var role = item?.Role switch
            {
                "routine" => ObjectiveRole.Routine,
                "implementation" => ObjectiveRole.Implementation,
                "review" => ObjectiveRole.Review,
                _ => throw new JsonException("An assignment has an unknown role.")
            };
            return new ObjectiveStep(new WorkTask(item!.Id ?? "", item.Title ?? "", item.Objective ?? "",
                item.Acceptance ?? "", item.DependsOn ?? []), role);
        }).ToArray();
        TaskGraph.Validate(steps.Select(s => s.Task).ToArray());
        return steps;
    }

    private static ReviewReply ParseReview(string text)
    {
        using var document = JsonDocument.Parse(Coordinator.UnwrapJson(text));
        var root = document.RootElement;
        if (root.Get("accepted").ValueKind is not (JsonValueKind.True or JsonValueKind.False) || root.Str("feedback") is not string feedback)
            throw new JsonException("Review requires accepted and feedback fields.");
        return new ReviewReply(root.True("accepted"), feedback);
    }

    private static JsonElement ParseSchema(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static string Bound(string text, int length)
    {
        text = TextSafety.Clean(text);
        return text[..Math.Min(length, text.Length)];
    }
}
