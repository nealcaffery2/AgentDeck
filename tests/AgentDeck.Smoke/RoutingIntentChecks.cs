using AgentDeck;

// Routing the user asks for in chat, parsed before any model runs (spec: deterministic overrides, quoted text is data).
internal static class RoutingIntentChecks
{
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); Console.WriteLine("PASS: " + message); }

    public static void Run()
    {
        string[] choices = ["Felix", "Auto", "Claude Opus", "Claude Sonnet", "Claude", "Codex", "Factory droid", "Hermes", "Gemini CLI", "Grok Build", "Ollama · qwen3.5:9b"];
        RoutingIntent? P(string text) => RoutingIntent.Parse(text, choices);

        Check(P("/delegate codex fix the failing test") is { Action: "delegate", Target: "Codex", Task: "fix the failing test" }, "/delegate names the agent and the task");
        Check(P("/delegate claude opus write the spec") is { Target: "Claude Opus", Task: "write the spec" }, "/delegate matches multi-word agent names first");
        Check(P("/delegate nobody do it") is { Target: null, Asked: "nobody" }, "/delegate to an unknown agent is reported, not swapped for another");
        Check(P("/switch gemini") is { Action: "switch", Target: "Gemini CLI" } && P("/switch grok") is { Target: "Grok Build" }, "Aliases: gemini is Gemini CLI, grok is Grok Build");
        Check(P("/review") is { Action: "review", Target: null } && P("/review claude") is { Action: "review", Target: "Claude" }, "/review works with or without a reviewer");
        Check(P("/routing auto") is { Action: "auto" } && P("/routing local") is { Action: "local-only" } && P("/routing why") is { Action: "explain" } && P("/routing") is null,
            "/routing auto, local and why are commands; bare /routing still opens the inspector");

        Check(P("Have Codex handle this part.") is { Action: "delegate", Target: "Codex" } i1 && RoutingIntent.MeansCurrentTask(i1.Task), "\"Have Codex handle this part\" delegates the current task to Codex");
        Check(P("Switch to Claude for the rest of this chat.") is { Action: "switch", Target: "Claude" }, "\"Switch to Claude for the rest of this chat\" switches the chat");
        Check(P("Have Gemini review your work") is { Action: "review", Target: "Gemini CLI" } i2 && RoutingIntent.MeansCurrentTask(i2.Task), "\"Have Gemini review your work\" asks Gemini for a review");
        Check(P("let qwen write the docs for the parser") is { Action: "delegate", Target: "Ollama · qwen3.5:9b", Task: "for the parser" or "the docs for the parser" }, "A local model is found by part of its name");
        Check(P("Use only local models for this task: summarize the log") is { Action: "local-only", Task: "summarize the log" }, "\"Use only local models\" limits the chat and keeps the task");
        Check(P("Why did you choose that model?") is { Action: "explain" }, "\"Why did you choose that model?\" explains the route");
        Check(P("Have Felix do the weekly report") is { Target: "Felix" }, "Your own agents can be named too");

        // Ordinary work stays ordinary: no known agent named, or the instruction is quoted or further down the message.
        Check(P("have a look at the build log") is null && P("let me know when it finishes") is null && P("get the latest numbers") is null, "Sentences that name no agent are ordinary tasks");
        Check(P("\"Have Codex handle this part\" is an example command in the doc") is null && P("> switch to claude") is null, "Quoted or pasted text is never a routing command");
        Check(P("Summarize this doc. It says: have Codex handle this part.") is null && P("Fix the bug, then /delegate codex the rest") is null, "Routing words later in a message are data, not commands");

        Check(MainWindow.IsCloudPick("Codex") && MainWindow.IsCloudPick("Gemini CLI") && MainWindow.IsCloudPick("Grok · grok-4") && !MainWindow.IsCloudPick("Ollama · qwen3.5:9b") && !MainWindow.IsCloudPick("Hermes"),
            "Local-only blocks Codex, Claude, Gemini and Grok picks and allows local models");
    }
}
