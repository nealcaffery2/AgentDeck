using System.IO;
using System.Text.Json;

namespace AgentDeck;

internal static class ClaudeClient
{
    public static async Task VerifyAsync(string workspace, CancellationToken ct)
    {
        Directory.CreateDirectory(workspace);
        using var cli = new ProviderProcess("claude", workspace, ["auth", "status", "--json"]);
        var result = await cli.ReadAllAsync(ct);
        if (await cli.ExitAsync(ct) != 0)
            throw new InvalidOperationException("Claude Code needs a subscription login. Run claude auth login in a terminal and refresh health.");
        using var document = JsonDocument.Parse(result);
        var account = document.RootElement;
        if (!account.True("loggedIn") || account.Str("authMethod") != "claude.ai" || account.Str("apiProvider") != "firstParty")
            throw new InvalidOperationException("Claude Code did not report a first-party Claude subscription login.");
    }

    public static async Task<AgentResult> RunAsync(string workspace, string prompt, Action<string> delta, CancellationToken ct)
    {
        await VerifyAsync(workspace, ct);
        using var cli = new ProviderProcess("claude", workspace, ["--print", "--verbose", "--output-format", "stream-json",
            "--include-partial-messages", "--setting-sources", "", "--strict-mcp-config", "--mcp-config", "{\"mcpServers\":{}}",
            "--tools", "", "--disable-slash-commands", "--no-chrome", "--no-session-persistence", "--permission-mode", "dontAsk"]);
        await cli.WriteAndCloseAsync(prompt, ct);
        AgentResult? result = null;
        while (await cli.ReadLineAsync(ct) is string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var document = JsonDocument.Parse(line);
            var message = document.RootElement;
            if (message.Str("type") == "stream_event" && message.Get("event").Get("delta").Str("text") is string chunk)
                delta(chunk);
            if (message.Str("type") != "result")
                continue;
            var text = message.Str("result") ?? "Claude Code did not return an answer.";
            if (message.True("is_error") || message.Str("subtype") != "success")
                throw new InvalidOperationException(TextSafety.Clean(text));
            var usage = message.Get("usage");
            result = new AgentResult(TextSafety.Clean(text), usage.Int("input_tokens"), usage.Int("output_tokens"));
        }
        if (await cli.ExitAsync(ct) != 0 || result is null)
            throw await cli.FailureAsync("Claude Code", ct);
        return result;
    }
}
