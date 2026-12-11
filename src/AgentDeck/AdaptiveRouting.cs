using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace AgentDeck;

internal enum FailureKind { None, MissingTool, PermissionDenied, Network, InvalidOutput, ContextLimit, UsageLimit, FalseClaim, Cancelled, Unknown }
internal enum NextStep { Stop, RetrySame, SwitchRoute }

/// <summary>Turns an exception into a routing decision, so the same route never repeats a failure that cannot change.</summary>
internal static class RouteFailure
{
    public static FailureKind Classify(Exception ex)
    {
        if (ex is AggregateException { InnerExceptions.Count: > 0 } many) ex = many.InnerExceptions[0];
        var text = ex.Message;
        bool Has(params string[] terms) => terms.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));
        return ex switch
        {
            OperationCanceledException => FailureKind.Cancelled,
            UnexecutedToolTaskException => FailureKind.FalseClaim,
            DownloadVerificationException or JsonException => FailureKind.InvalidOutput,
            UnauthorizedAccessException => FailureKind.PermissionDenied,
            HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => FailureKind.UsageLimit,
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => FailureKind.PermissionDenied,
            // Ollama answers 400 when a model is sent tools or images it cannot take.
            HttpRequestException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.NotImplemented } => FailureKind.MissingTool,
            HttpRequestException or SocketException => FailureKind.Network,
            _ when LimitHandoff.IsUsageLimit(text) => FailureKind.UsageLimit,
            _ when Has("does not support tools", "does not report the required capabilities", "outside this task's allowed capabilities", "supports text input") => FailureKind.MissingTool,
            _ when Has("output limit", "length limit", "context limit", "context length", "context window", "too many tokens") => FailureKind.ContextLimit,
            _ when Has("declined", "permission", "not authorized", "approval") => FailureKind.PermissionDenied,
            IOException => FailureKind.Network,
            _ => FailureKind.Unknown
        };
    }

    /// <summary>A passing problem gets one more try on the same route; a missing ability never does.</summary>
    public static NextStep Next(FailureKind kind, int sameRouteRetries) => kind switch
    {
        FailureKind.Network or FailureKind.InvalidOutput => sameRouteRetries == 0 ? NextStep.RetrySame : NextStep.SwitchRoute,
        FailureKind.MissingTool or FailureKind.FalseClaim or FailureKind.ContextLimit or FailureKind.UsageLimit => NextStep.SwitchRoute,
        _ => NextStep.Stop // permission, cancellation, unknown: never worked around
    };

    /// <summary>The same decision inside the attempt limits from Settings: attemptsUsed counts every try for this request,
    /// the first included. An agent that used its own tries moves on; a request that used them all stops.</summary>
    public static NextStep Next(FailureKind kind, int sameRouteRetries, int attemptsUsed, int maxPerAgent, int maxTotal)
    {
        if (attemptsUsed >= Math.Max(1, maxTotal)) return NextStep.Stop;
        var step = Next(kind, sameRouteRetries);
        return step == NextStep.RetrySame && sameRouteRetries + 1 >= Math.Max(1, maxPerAgent) ? NextStep.SwitchRoute : step;
    }

    /// <summary>Outages, permission refusals, plan limits and cancellations are not the executor's fault and do not lower its record.</summary>
    public static bool Blames(FailureKind kind) => kind is FailureKind.MissingTool or FailureKind.FalseClaim or FailureKind.InvalidOutput or FailureKind.ContextLimit or FailureKind.Unknown;

    public static string Label(FailureKind kind) => kind switch
    {
        FailureKind.MissingTool => "missing tool or ability", FailureKind.PermissionDenied => "permission denied", FailureKind.Network => "temporary network error",
        FailureKind.InvalidOutput => "invalid output", FailureKind.ContextLimit => "context or output limit", FailureKind.UsageLimit => "usage limit reached",
        FailureKind.FalseClaim => "claimed the work without doing it", FailureKind.Cancelled => "cancelled", _ => "unclassified error"
    };
}

/// <summary>One finished attempt. Verified means tools really ran or AgentDeck checked the result itself; a plain text answer is unverified.</summary>
internal sealed record RouteOutcome(DateTimeOffset At, string Executor, string Capability, bool Completed, bool Verified, FailureKind Failure, double Seconds, int? Tokens);

/// <summary>What each executor has actually managed on this PC, per kind of task. Kept in the SQLite journal.</summary>
internal sealed class RouteStats(IEnumerable<RouteOutcome> saved)
{
    public const string Native = "AgentDeck (built in)";
    public static RouteStats Current { get; set; } = new([]);
    private readonly List<RouteOutcome> items = saved.ToList();
    public IReadOnlyList<RouteOutcome> Items => items;

    public static string Key(Agent agent, LocalModel? model) => model is not null ? model.Id : agent.ToString();

    public void Add(RouteOutcome outcome)
    {
        items.Add(outcome);
        if (items.Count > 2000) items.RemoveRange(0, items.Count - 2000);
    }

    public (int Completed, int Failed) Count(string executor, string capability, DateTimeOffset now, int days = 30)
    {
        var recent = items.Where(o => o.Executor == executor && o.Capability == capability && o.At >= now.AddDays(-days)).ToArray();
        return (recent.Count(o => o.Completed), recent.Count(o => !o.Completed && RouteFailure.Blames(o.Failure)));
    }

    /// <summary>0 to 1. Starts at 0.5 with no history, and a couple of results move it only a little.</summary>
    public double Score(string executor, string capability, DateTimeOffset now)
    {
        var (completed, failed) = Count(executor, capability, now);
        return (completed + 1d) / (completed + failed + 2d);
    }

    /// <summary>Three failures of ability in a week with no success: rested for this kind of task until the oldest ages out or it succeeds once.</summary>
    public bool Rested(string executor, string capability, DateTimeOffset now)
    {
        var week = items.Where(o => o.Executor == executor && o.Capability == capability && o.At >= now.AddDays(-7)).ToArray();
        return !week.Any(o => o.Completed) && week.Count(o => o.Failure is FailureKind.MissingTool or FailureKind.FalseClaim) >= 3;
    }
}

/// <summary>Why a run went where it went, in plain lines. Shown by the routing inspector.</summary>
internal sealed class RouteTrace(string task)
{
    private readonly List<string> lines = [];
    private readonly DateTimeOffset started = DateTimeOffset.Now;
    public string Task { get; } = task.Length > 140 ? task[..140] + "…" : task;
    public string? Result { get; private set; }
    public void Ok(string text) => lines.Add("[OK] " + text);
    public void Skip(string text) => lines.Add("[--] " + text);
    public void Fail(string text) => lines.Add("[!!] " + text);
    public void Finish(string result, int? tokens = null)
    {
        if (Result is not null) return;
        lines.Add("");
        if (tokens is not null) lines.Add($"Model tokens used: {tokens:N0}");
        lines.Add($"Time: {(DateTimeOffset.Now - started).TotalSeconds:0.0}s");
        lines.Add("Result: " + (Result = result));
    }
    public override string ToString() => TextSafety.Clean(new StringBuilder().AppendLine("TASK: " + Task).AppendLine().AppendJoin(Environment.NewLine, lines).ToString());
}
