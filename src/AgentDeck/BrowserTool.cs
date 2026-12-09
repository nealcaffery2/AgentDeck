namespace AgentDeck;

// Chrome DevTools MCP in --autoConnect mode: agents attach to the user's running Chrome (remote debugging on at
// chrome://inspect/#remote-debugging) and Chrome asks for permission on each connection. Off unless Settings turns it on.
internal static class BrowserTool
{
    public static bool Enabled { get; set; }
    public const string Server = "agentdeck_chrome";
    private const string Package = "chrome-devtools-mcp@1.15.0";

    // AgentDeck's own Terminal and Browser tools are always on; the user's Chrome only when Settings allows it.
    public static string ClaudeConfig => "{\"mcpServers\":{" + DeckTools.ClaudeServers + (Enabled
        ? ",\"" + Server + "\":{\"command\":\"cmd\",\"args\":[\"/c\",\"npx\",\"-y\",\"" + Package + "\",\"--autoConnect\"]}" : "") + Connectors.ClaudeServers + "}}";

    public static string ClaudeAllowed => "mcp__" + DeckTools.Server + (Enabled ? ",mcp__" + Server : "") + Connectors.ClaudeAllowed;

    public static string CodexConfig => "mcp_servers={ " + DeckTools.CodexServer + (Enabled
        ? ", " + Server + " = { command = \"cmd\", args = [\"/c\", \"npx\", \"-y\", \"" + Package + "\", \"--autoConnect\"], startup_timeout_sec = 60 }" : "") + Connectors.CodexServers + " }";
}
