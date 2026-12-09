namespace AgentDeck;

// Chrome DevTools MCP in --autoConnect mode: agents attach to the user's running Chrome (remote debugging on at
// chrome://inspect/#remote-debugging) and Chrome asks for permission on each connection. Off unless Settings turns it on.
internal static class BrowserTool
{
    public static bool Enabled { get; set; }
    public const string Server = "agentdeck_chrome";
    private const string Package = "chrome-devtools-mcp@1.15.0";

    public static string ClaudeConfig => Enabled
        ? "{\"mcpServers\":{\"" + Server + "\":{\"command\":\"cmd\",\"args\":[\"/c\",\"npx\",\"-y\",\"" + Package + "\",\"--autoConnect\"]}}}"
        : """{"mcpServers":{}}""";

    public static string CodexConfig => Enabled
        ? "mcp_servers={ " + Server + " = { command = \"cmd\", args = [\"/c\", \"npx\", \"-y\", \"" + Package + "\", \"--autoConnect\"], startup_timeout_sec = 60 } }"
        : "mcp_servers={}";
}
