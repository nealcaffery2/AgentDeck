using AgentDeck;
using System.IO;
using System.Text.Json;

internal static class ConnectorChecks
{
    public static async Task LiveComposioAsync()
    {
        try
        {
            Connectors.Apply([]);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var count = await Connectors.VerifyCodexAsync("composio", "https://connect.composio.dev/mcp", Path.Combine(Path.GetTempPath(), "AgentDeck-connector-check"), timeout.Token);
            Console.WriteLine($"PASS: LIVE Composio authenticated tool discovery via Codex ({count} tools; no tool executed)");
        }
        finally { Connectors.Apply([]); }
    }

    public static void Run()
    {
        void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            Console.WriteLine("PASS: " + message);
        }
        try
        {
            Connectors.Apply([new("composio", true, null, SignedIn: true, OAuthProviders: ["Codex"])]);
            Check(Connectors.CodexIds.Contains("composio") && !Connectors.ClaudeAllowed.Contains("composio"), "OAuth connector permissions follow the provider that actually signed in");
            Connectors.Apply([new("composio", true, null, SignedIn: true)]);
            Check(Connectors.CodexServers.Contains("composio") && Connectors.ClaudeServers.Contains("composio"), "Existing OAuth connection records remain compatible");
            Connectors.Apply([new("custom", true, null, "https://example.invalid/mcp", new() { ["Authorization"] = Connectors.Protect("Bearer fixture") }, Name: "Custom")]);
            var configText = CodexClient.McpConfig(["custom", "composio", "user.with.dots"]);
            Check(configText.Contains("custom = { url") && !configText.Contains("\"custom\" = { enabled = false }") && configText.Contains("\"composio\" = { enabled = false }") && configText.Contains("\"user.with.dots\" = { enabled = false }"),
                "Codex keeps active custom servers and disables inactive built-ins and quoted user server names");
            Check(Connectors.CodexServers.Contains("enabled = true"), "Enabled connectors override a disabled user configuration");
            using var config = JsonDocument.Parse(BrowserTool.ClaudeConfig);
            Check(config.RootElement.GetProperty("mcpServers").GetProperty("custom").GetProperty("headers").GetProperty("Authorization").GetString() == "${AGENTDECK_MCP_CUSTOM_0}", "Custom connector headers remain environment references");
            Connectors.Apply([new("agentmail", true, "damaged-base64")]);
            Check(Connectors.Active.Count == 0 && Environment.GetEnvironmentVariable("AGENTDECK_MCP_CUSTOM_0") is null, "Damaged saved credentials do not crash startup and removed headers are cleared");
        }
        finally { Connectors.Apply([]); }
    }
}
