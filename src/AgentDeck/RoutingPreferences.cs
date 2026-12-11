using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>
/// A routing preference the user saved on purpose ("remember Codex is better at fixing my mod configurations").
/// Soft: it picks the agent only on Smart routing, only when nothing more specific applies (a /delegate, a model picked in
/// the composer, local-only), and the capability checks still run, so a preferred agent without the needed tools is passed over.
/// Kept apart from the learned track record (RouteStats): what the user said is never overwritten by what was observed.
/// </summary>
internal sealed record RoutingPreference(string Topic, string Agent, DateTimeOffset Saved);

internal static partial class RoutingPreferences
{
    public const string StoreKey = "routing-preferences";
    public const int Max = 50;
    private static readonly HashSet<string> Filler = ["the", "and", "for", "with", "my", "our", "your", "this", "that", "stuff", "things", "anything", "tasks", "task", "work", "jobs", "job", "any", "all", "some"];

    /// <summary>The words that make up a topic: "fixing my mod configurations" is fix, mod, confi.</summary>
    internal static string[] Words(string topic) => Word().Matches(topic.ToLowerInvariant()).Select(m => m.Value)
        .Where(w => w.Length >= 3 && !Filler.Contains(w)).Select(Stem).Distinct().ToArray();

    // Five letters is enough to tie "configurations" to "config" and "fixing" to "fix" without a stemming library.
    private static string Stem(string word) => word.Length <= 5 ? word.TrimEnd('s') is { Length: >= 3 } t ? t : word : word[..5];

    /// <summary>A topic covers a request when every topic word appears in it (by stem).</summary>
    public static bool Covers(string topic, string prompt)
    {
        var need = Words(topic);
        if (need.Length == 0) return false;
        var have = Word().Matches(prompt.ToLowerInvariant()).Select(m => Stem(m.Value)).ToHashSet();
        return need.All(w => have.Contains(w) || have.Any(h => h.Length >= 3 && (h.StartsWith(w) || w.StartsWith(h))));
    }

    /// <summary>The most specific saved preference for this request: most topic words, then the newest.</summary>
    public static RoutingPreference? Match(IEnumerable<RoutingPreference> saved, string prompt) =>
        saved.Where(p => Covers(p.Topic, prompt)).OrderByDescending(p => Words(p.Topic).Length).ThenByDescending(p => p.Saved).FirstOrDefault();

    /// <summary>Adds or replaces the preference for this topic. Bounded so a runaway chat cannot grow the store forever.</summary>
    public static RoutingPreference[] Save(IEnumerable<RoutingPreference> saved, string topic, string agent, DateTimeOffset now)
    {
        topic = Regex.Replace(topic.Trim().TrimEnd('.', '!', '?'), @"\s+", " ");
        if (Words(topic).Length == 0 || topic.Length > 120) throw new InvalidOperationException("Name the kind of task in a few words, for example: remember Codex is better at fixing mod configurations.");
        var key = string.Join(' ', Words(topic));
        return saved.Where(p => string.Join(' ', Words(p.Topic)) != key).Append(new RoutingPreference(topic, agent, now))
            .OrderByDescending(p => p.Saved).Take(Max).ToArray();
    }

    /// <summary>Removes preferences whose topic matches what the user named, or all of an agent's when the agent is named.</summary>
    public static (RoutingPreference[] Kept, RoutingPreference[] Removed) Forget(IEnumerable<RoutingPreference> saved, string what, IReadOnlyList<string> choices)
    {
        var all = saved.ToArray();
        var agent = RoutingIntent.Resolve(what, choices);
        var gone = all.Where(p => agent is not null ? p.Agent == agent : what.Trim() is "all" or "everything" || Covers(what, p.Topic) || Covers(p.Topic, what)).ToArray();
        return (all.Except(gone).ToArray(), gone);
    }

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex Word();
}
