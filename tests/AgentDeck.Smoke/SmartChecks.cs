using System.Text.Json;
using AgentDeck;

internal static class SmartChecks
{
    public static void Run()
    {
        var smart = new Settings(Mode: Smart.SmartMode);
        var max = new Settings(Mode: Smart.TokenMax);
        Require(Smart.Heuristic("summarize this changelog").Item1 == Tier.Light, "Simple verb is a Light task");
        Require(Smart.Heuristic("Refactor the auth flow and debug the race condition across the services, then explain the root cause in detail so the team can follow it up.").Item1 == Tier.Heavy, "Design and debugging words make a Heavy task");
        Require(Smart.Heuristic(new string('x', 4500)).Item1 == Tier.Heavy, "A very long prompt is Heavy");

        var light = Smart.Decide(smart, Tier.Light, "rules", false, false);
        Require(light.ClaudeModel == "haiku" && light.CodexEffort == "low" && light.Style == "Terse", "Light task downgrades the model, effort and answer length");
        var heavy = Smart.Decide(smart, Tier.Heavy, "rules", false, false);
        Require(heavy.ClaudeModel == "opus" && heavy.CodexEffort == "high" && heavy.Style == "Normal", "Heavy task keeps the largest model");
        var capped = Smart.Decide(max, Tier.Heavy, "rules", false, false);
        Require(capped.ClaudeModel == "sonnet" && capped.Aggressive, "Token-max drops Heavy one size, never to the smallest");
        Require(Smart.Floor(light).ClaudeModel == "sonnet", "Planning and review stages never use the smallest model");
        Require(Smart.Decide(smart with { OutputStyle = "Detailed" }, Tier.Light, "rules", false, false).Style == "Detailed", "A chosen answer length overrides Auto");

        static JsonElement Reply(double score, double confidence, double noul) => JsonDocument.Parse(
            $"{{\"answers\":{{\"difficulty\":{{\"type\":\"score\",\"score\":{score},\"confidence\":{confidence}}},\"mechanical\":{{\"type\":\"noul\",\"noul\":{noul}}}}}}}").RootElement;
        Require(Smart.ParseJev(Reply(0.1, 0.9, 0.95), Tier.Standard) == (Tier.Light, true), "Confident Jev answer sets the tier and mechanical flag");
        Require(Smart.ParseJev(Reply(0.1, 0.3, 0.2), Tier.Standard) == (Tier.Standard, false), "Low-confidence Jev answer rounds up to the rules tier");

        Require(Smart.Compact("a\r\n\r\n\r\n\r\nb  \nx\nx\nx\nx\n\u001b[31mred\u001b[0m", false) == "a\n\n\nb\nx\n[line repeated 4 times]\nred", "Compaction is lossless tidying");
        var log = string.Join('\n', Enumerable.Range(0, 900).Select(i => "line " + i));
        var trimmed = Smart.Compact(log, true);
        Require(trimmed.Contains("[580 lines omitted") && trimmed.EndsWith("line 899") && trimmed.StartsWith("line 0"), "Token-max trims the middle of long logs and says so");
        Require(Smart.Compact(log, false).Split('\n').Length == 900, "Normal compaction keeps every distinct line");
        Require(Smart.WithStyle("q", "Terse").StartsWith("q\n\n") && Smart.WithStyle("q", "Normal") == "q", "Output style only appends to the prompt");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
