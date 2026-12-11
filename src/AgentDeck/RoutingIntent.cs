using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>
/// A routing instruction the user typed: "/delegate codex fix the build", "have Claude review that", "switch to Gemini",
/// "use only local models", "why did you choose that model?". Parsed here, before any model sees the message, so a worker
/// model never has to honor (or can override) the user's choice. Only the start of the user's own message counts:
/// quoted text, pasted documents and tool output further down are data, never routing commands.
/// </summary>
internal sealed record RoutingIntent(string Action, string? Target, string Task, string? Asked = null)
{
    public const string Delegate = "delegate", Switch = "switch", Review = "review", LocalOnly = "local-only", Auto = "auto", Explain = "explain";

    private static readonly Regex SlashCommand = new(@"^/(delegate|switch|review|routing)\b\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex SwitchTo = new(@"^(?:please\s+)?(?:switch|change|move)\s+(?:over\s+)?to\s+(.+?)(?:\s+for\s+(?:the\s+rest\s+of\s+)?(?:this|the)\s+(?:chat|conversation|session))?[.!]?$", RegexOptions.IgnoreCase);
    private static readonly Regex ReviewBy = new(@"^(?:please\s+)?(?:have|let|ask|get)\s+(.+?)\s+(?:to\s+)?(?:review|check|double[- ]check)\b\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex DelegateTo = new(@"^(?:please\s+)?(?:have|let|ask|get)\s+(.+?)\s+(?:to\s+)?(?:do|handle|take|finish|write|fix|implement|build|draft|answer|research)\b\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex LocalOnlyAsk = new(@"^(?:please\s+)?(?:use\s+)?(?:only\s+local(?:\s+models?)?|local(?:\s+models?)?\s+only)\b", RegexOptions.IgnoreCase);
    private static readonly Regex ExplainAsk = new(@"^why\s+did\s+(?:you|it|agentdeck)\s+(?:choose|pick|use|route\s+to)\b", RegexOptions.IgnoreCase);

    /// <summary>The intent at the start of the message, or null for an ordinary task. Natural-language forms only count
    /// when they name a known agent, so "have a look at this" or "let me know" stay ordinary tasks.</summary>
    public static RoutingIntent? Parse(string prompt, IReadOnlyList<string> choices)
    {
        var text = prompt.Trim();
        if (text.Length == 0 || text[0] is '"' or '\'' or '>' or '`') return null; // quoted or pasted text is never a command
        if (SlashCommand.Match(text) is { Success: true } slash)
        {
            var verb = slash.Groups[1].Value.ToLowerInvariant();
            var rest = slash.Groups[2].Value.Trim();
            if (verb == "routing")
                return rest.ToLowerInvariant() switch
                {
                    "auto" or "smart" => new(Auto, null, ""),
                    "local" or "local-only" or "local only" => new(LocalOnly, null, ""),
                    "why" or "explain" => new(Explain, null, ""),
                    _ => null, // bare /routing keeps opening the inspector
                };
            var (target, task, asked) = SplitTarget(rest, choices);
            return verb switch
            {
                "switch" => new(Switch, target, "", asked),
                "review" => new(Review, target, task, asked),
                _ => new(Delegate, target, task, asked),
            };
        }
        if (ExplainAsk.IsMatch(text)) return new(Explain, null, "");
        if (LocalOnlyAsk.Match(text) is { Success: true } local) return new(LocalOnly, null, StripLocalTail(text[local.Length..]));
        if (SwitchTo.Match(text) is { Success: true } sw && Resolve(sw.Groups[1].Value, choices) is { } switchTarget) return new(Switch, switchTarget, "");
        if (ReviewBy.Match(text) is { Success: true } rv && Resolve(rv.Groups[1].Value, choices) is { } reviewer) return new(Review, reviewer, rv.Groups[2].Value.Trim());
        if (DelegateTo.Match(text) is { Success: true } dl && Resolve(dl.Groups[1].Value, choices) is { } doer) return new(Delegate, doer, dl.Groups[2].Value.Trim());
        return null;
    }

    /// <summary>"this", "this part", "it" and an empty task mean the task already in the chat.</summary>
    public static bool MeansCurrentTask(string task) =>
        Regex.IsMatch(task.Trim().TrimEnd('.', '!'), @"^(?:|it|this|that|this\s+part|that\s+part|this\s+one|the\s+rest|your\s+work|that\s+result|the\s+(?:last\s+)?answer)$", RegexOptions.IgnoreCase);

    /// <summary>Maps what the user typed ("codex", "Claude", "qwen", "gemini", an agent's name) to a composer pick.
    /// Exact names win, then a pick that starts with it, then a local model whose name contains it.</summary>
    public static string? Resolve(string typed, IReadOnlyList<string> choices)
    {
        var name = Regex.Replace(typed.Trim().TrimEnd('.', '!', ','), @"^(?:the\s+)?", "", RegexOptions.IgnoreCase).Trim();
        if (name.Length < 2) return null;
        var alias = name.ToLowerInvariant() switch { "gemini" => "Gemini CLI", "grok" => "Grok Build", "droid" or "factory" => "Factory droid", "gpt" or "openai" or "chatgpt" => "Codex", _ => name };
        return choices.FirstOrDefault(c => c.Equals(alias, StringComparison.OrdinalIgnoreCase))
            ?? choices.FirstOrDefault(c => c.StartsWith(alias + " ", StringComparison.OrdinalIgnoreCase))
            ?? choices.FirstOrDefault(c => (c.StartsWith("Ollama · ") || c.StartsWith("GGUF · ")) && c.Contains(alias, StringComparison.OrdinalIgnoreCase));
    }

    // "/delegate codex fix the build": the longest leading words that name an agent are the target, the rest is the task.
    private static (string? Target, string Task, string? Asked) SplitTarget(string rest, IReadOnlyList<string> choices)
    {
        var words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var n = Math.Min(3, words.Length); n >= 1; n--)
            if (Resolve(string.Join(' ', words[..n]), choices) is { } target) return (target, string.Join(' ', words[n..]), null);
        return (null, rest, words.FirstOrDefault()); // named something AgentDeck does not have: report it, never substitute
    }

    private static string StripLocalTail(string rest) => Regex.Replace(rest.Trim(), @"^(?:for\s+(?:this|the)\s+(?:task|chat)|here)?[\s.,:;!-]*", "", RegexOptions.IgnoreCase);
}
