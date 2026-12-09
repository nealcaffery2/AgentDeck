using System.IO;

namespace AgentDeck;

// Chrome DevTools MCP in --autoConnect mode: agents attach to the user's running Chrome (remote debugging on at
// chrome://inspect/#remote-debugging) and Chrome asks for permission on each connection. Off unless Settings turns it on.
internal static class BrowserTool
{
    public static bool Enabled { get; set; }
    public const string Server = "agentdeck_chrome";
    private const string Package = "chrome-devtools-mcp@1.15.0";

    // Saved logins in the vault. When there are any and the proxy is installed, Chrome is reached through it so {{vault:...}} placeholders work.
    public static int VaultEntries { get; set; }

    static string? Proxy
    {
        get
        {
            if (VaultEntries == 0) return null;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                foreach (var candidate in new[] { Path.Combine(dir.FullName, "AgentDeck.Mcp.exe"), Path.Combine(dir.FullName, "artifacts", "mcp", "AgentDeck.Mcp.exe") })
                    if (File.Exists(candidate)) return candidate;
            return null;
        }
    }

    public static string ClaudeConfig => !Enabled ? """{"mcpServers":{}}"""
        : Proxy is { } proxy
            ? "{\"mcpServers\":{\"" + Server + "\":{\"command\":" + System.Text.Json.JsonSerializer.Serialize(proxy) + ",\"args\":[\"--browser-proxy\"]}}}"
            : "{\"mcpServers\":{\"" + Server + "\":{\"command\":\"cmd\",\"args\":[\"/c\",\"npx\",\"-y\",\"" + Package + "\",\"--autoConnect\"]}}}";

    public static string CodexConfig => !Enabled ? "mcp_servers={}"
        : Proxy is { } proxy
            ? "mcp_servers={ " + Server + " = { command = '" + proxy + "', args = [\"--browser-proxy\"], startup_timeout_sec = 60 } }"
            : "mcp_servers={ " + Server + " = { command = \"cmd\", args = [\"/c\", \"npx\", \"-y\", \"" + Package + "\", \"--autoConnect\"], startup_timeout_sec = 60 } }";
}
