using System.IO;
using System.Text;
using System.Text.Json;

namespace AgentDeck;

internal enum Agent { Codex, Claude, Ollama }
internal sealed record Roster(bool Codex, bool Claude, LocalModel[] Models);
internal sealed record Assignment(DateTimeOffset At, Agent Agent, int Weight, bool Succeeded, int? Input, int? Output);
internal sealed record RunRecord(string Id, string Project, string Objective, string Status, DateTimeOffset Updated);
internal sealed record RunEvent(Agent Agent, string Stage, string? Output = null, bool Final = false);
internal sealed record Handoff(string Objective, string Acceptance, string? ExactResponse);

internal static class Coordinator
{
    public static readonly string[] Modes =
        ["Automatic balanced", "Favor GPT", "Favor Claude", "Local-first", "GPT only", "Claude only", "Manual assignment"];

    public static (Agent Agent, LocalModel? Model) Route(Settings settings, Roster roster, IReadOnlyList<Assignment> usage,
        bool vision, bool simple, bool delegateLocally, DateTimeOffset now)
    {
        var models = roster.Models.Where(m => m.Completion && (!vision || m.Vision)).ToArray();
        var local = settings.LocalPaused ? null : models.FirstOrDefault(m => m.Name == settings.LocalModel) ??
            models.FirstOrDefault(m => m.Name == "qwen3.5:9b") ?? models.FirstOrDefault();
        var codex = !settings.CodexPaused && roster.Codex;
        var claude = !settings.ClaudePaused && roster.Claude && !vision;

        Agent[] candidates = settings.Mode switch
        {
            "GPT only" => [Agent.Codex],
            "Claude only" => [Agent.Claude],
            "Manual assignment" => [settings.ManualAgent],
            _ => [Agent.Codex, Agent.Claude, Agent.Ollama]
        };
        var recent = usage.Where(x => x.At >= now.AddDays(-7)).ToArray();
        var target = settings.Mode switch { "Favor GPT" => 0.75, "Favor Claude" => 0.25, _ => 0.5 };
        var frontier = candidates.Where(a => a switch
        {
            Agent.Codex => codex,
            Agent.Claude => claude,
            _ => false
        }).OrderBy(a => recent.Where(x => x.Agent == a).Sum(x => x.Weight) / (a == Agent.Codex ? target : 1 - target))
          .ThenBy(a => a == Agent.Claude && settings.Mode == "Favor Claude" ? 0 : 1)
          .ThenBy(a => recent.Where(x => x.Agent == a).Select(x => x.At).DefaultIfEmpty(DateTimeOffset.MinValue).Max())
          .Select(a => (Agent?)a).FirstOrDefault();
        var localAllowed = local is not null && candidates.Contains(Agent.Ollama);
        if (delegateLocally)
        {
            if (!localAllowed || frontier is null)
                throw new InvalidOperationException("Delegation needs an available senior agent and a compatible local model. Check routing and provider settings.");
            return (frontier.Value, local);
        }
        if (localAllowed && (frontier is null || simple || settings.Mode == "Local-first"))
            return (Agent.Ollama, local);
        if (frontier is not null)
            return (frontier.Value, null);
        throw new InvalidOperationException(vision
            ? "No available agent in the selected mode supports these images. Enable Codex or a local vision model."
            : "No available agent in the selected mode. Refresh health or change routing in Settings.");
    }

    public static bool IsSimple(string prompt) =>
        new[] { "summarize", "extract", "format", "classify", "list", "explain", "translate" }
            .Any(verb => prompt.TrimStart().StartsWith(verb + " ", StringComparison.OrdinalIgnoreCase))
        && prompt.Length < 6000;

    public static async Task RunAsync(string workspace, (Agent Agent, LocalModel? Model) route, string prompt, Attachment[] images,
        bool delegateLocally, Action<RunEvent> notify, Action<Assignment> record, CancellationToken ct)
    {
        if (!delegateLocally)
        {
            await ExecuteAsync(route.Agent, route.Model, "Response", prompt, images, null, workspace, notify, record, ct);
            return;
        }

        var schema = new
        {
            type = "object",
            properties = new
            {
                objective = new { type = "string" },
                acceptance = new { type = "string" },
                exactResponse = new { type = new[] { "string", "null" } }
            },
            required = new[] { "objective", "acceptance", "exactResponse" },
            additionalProperties = false
        };
        var handoffRequest = """
            Convert the user request into one independently executable assignment for a local text/vision model.
            Preserve the actual request and include enough context, with concise measurable acceptance criteria.
            The worker has the same attachments as you. It can produce a text result only. It has no external tools.
            Return only a JSON object with objective, acceptance, and exactResponse. Set exactResponse to null unless
            the user explicitly requested a short literal answer. Do not perform the task yourself.
            """;
        var plan = await ExecuteAsync(route.Agent, null, "Senior handoff", $"{handoffRequest}\n\n{prompt}", images,
            schema, workspace, notify, record, ct);
        var handoff = JsonSerializer.Deserialize<Handoff>(plan.Text, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (handoff is null || string.IsNullOrWhiteSpace(handoff.Objective) || handoff.Objective.Length > 12000 ||
            string.IsNullOrWhiteSpace(handoff.Acceptance) || handoff.Acceptance.Length > 3000)
            throw new InvalidOperationException("The senior response did not contain a valid bounded handoff.");

        var workerPrompt = $"Objective:\n{handoff.Objective}\n\nAcceptance criteria:\n{handoff.Acceptance}";
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var answer = await ExecuteAsync(Agent.Ollama, route.Model, attempt == 1 ? "Delegated worker" : "Worker retry",
                workerPrompt, images, null, workspace, notify, record, ct);
            if (handoff.ExactResponse is null || answer.Text.Trim() == handoff.ExactResponse.Trim())
            {
                notify(new RunEvent(Agent.Ollama, handoff.ExactResponse is null
                    ? "Worker returned a result. Review against the handoff criteria."
                    : "Validation passed: exact response.", Final: true));
                return;
            }
            workerPrompt += "\n\nThe previous response failed exact-output validation. Return only the requested text.";
        }
        throw new InvalidOperationException("The local response failed exact-output validation twice. Review the worker output or assign the task to a senior agent.");
    }

    private static async Task<AgentResult> ExecuteAsync(Agent agent, LocalModel? model, string stage, string prompt,
        Attachment[] images, object? schema, string workspace, Action<RunEvent> notify, Action<Assignment> record, CancellationToken ct)
    {
        notify(new RunEvent(agent, stage));
        var partial = new StringBuilder();
        void Delta(string chunk)
        {
            partial.Append(chunk);
            notify(new RunEvent(agent, stage, TextSafety.Clean(partial.ToString())));
        }

        var weight = IsSimple(prompt) ? 1 : 2;
        var dispatched = false;
        try
        {
            AgentResult result;
            switch (agent)
            {
                case Agent.Codex:
                    using (var codex = new CodexClient(workspace))
                    {
                        await codex.InitializeAsync(ct);
                        dispatched = true;
                        result = await codex.RunAsync(TextSafety.Clean(prompt), images, schema, Delta, ct);
                    }
                    break;
                case Agent.Claude:
                    if (images.Length > 0)
                        throw new InvalidOperationException("This Claude Code adapter currently accepts text only.");
                    await ClaudeClient.VerifyAsync(workspace, ct);
                    dispatched = true;
                    result = await ClaudeClient.RunAsync(workspace, TextSafety.Clean(prompt), Delta, ct);
                    break;
                default:
                    dispatched = true;
                    result = await OllamaClient.RunAsync(model ?? throw new InvalidOperationException("No local model was selected."),
                        TextSafety.Clean(prompt), images, Delta, ct);
                    break;
            }
            record(new Assignment(DateTimeOffset.Now, agent, weight, true, result.InputTokens, result.OutputTokens));
            notify(new RunEvent(agent, stage, result.Text, true));
            return result;
        }
        catch
        {
            if (dispatched)
                record(new Assignment(DateTimeOffset.Now, agent, weight, false, null, null));
            throw;
        }
    }
}
