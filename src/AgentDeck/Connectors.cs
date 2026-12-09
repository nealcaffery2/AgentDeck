using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Connectors: hosted MCP servers that Codex and Claude get on every run. Keys are kept with Windows DPAPI
// (this user only) and reach the agent CLIs as environment variables of AgentDeck's process, never on a command line.
internal sealed record ConnectorDef(string Id, string Name, string What, string KeyLabel, string? Url, string? Header, string? Prefix, string Signup, string Cost);

internal sealed record ConnectorState(string Id, bool On, string? Secret, string? Url = null, Dictionary<string, string>? Headers = null);

internal static class Connectors
{
    public static readonly ConnectorDef[] All =
    [
        new("composio", "Composio", "1,000+ apps (Gmail, Slack, GitHub, Notion, Orgo cloud computers, ...) behind one MCP server. Agents send you a link the first time they need an account.",
            "Composio API key", null, null, null, "https://dashboard.composio.dev", "Free tier; paid plans from $29/mo"),
        new("agentmail", "AgentMail", "Real email inboxes for agents: send, receive and read mail.",
            "AgentMail API key", "https://mcp.agentmail.to/mcp", "x-api-key", "", "https://console.agentmail.to", "Free: 3 inboxes, 3,000 emails a month"),
        new("obsidian", "Obsidian", "Live vault search and edits through the Local REST API plugin (Obsidian must be open). The Library folder in Settings works without this.",
            "Local REST API key", "http://127.0.0.1:27123/mcp/", "Authorization", "Bearer ", "https://github.com/coddingtonbear/obsidian-local-rest-api", "Free"),
        new("agentphone", "AgentPhone", "Phone numbers, SMS and voice calls for agents (US and Canada). Every call and text asks you to confirm first.",
            "AgentPhone API key", "https://mcp.agentphone.ai/mcp", "Authorization", "Bearer ", "https://agentphone.ai", "Paid after $5 credit: $3/mo a number, 13c/min, 2c/SMS"),
    ];

    public const string PhoneHarness = "phone-harness";

    public static string Env(string id, int index) => $"AGENTDECK_MCP_{id.ToUpperInvariant()}_{index}";

    public static string Protect(string text) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

    public static string Unprotect(string text) => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser));

    // The servers in use, with each header value already exported to an environment variable.
    public static List<(string Id, string Url, (string Name, string Env)[] Headers)> Active { get; private set; } = [];

    public static void Apply(IEnumerable<ConnectorState> states)
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.OfType<string>().Where(k => k.StartsWith("AGENTDECK_MCP_")))
            Environment.SetEnvironmentVariable(name, null);
        var active = new List<(string, string, (string, string)[])>();
        foreach (var state in states.Where(s => s.On && s.Secret is not null))
        {
            var def = All.FirstOrDefault(d => d.Id == state.Id);
            string secret;
            try { secret = Unprotect(state.Secret!); }
            catch (CryptographicException) { continue; } // saved by another Windows user or machine
            var headers = state.Headers is { Count: > 0 } saved
                ? saved.Select(h => (h.Key, Unprotect(h.Value))).ToArray()
                : def?.Header is { } header ? [(header, def.Prefix + secret)] : [];
            var url = state.Url ?? def?.Url;
            if (url is null || headers.Length == 0) continue;
            var exported = headers.Select((h, i) =>
            {
                Environment.SetEnvironmentVariable(Env(state.Id, i), h.Item2);
                return (h.Item1, Env(state.Id, i));
            }).ToArray();
            active.Add((state.Id, url, exported));
        }
        Active = active;
    }

    public static string ClaudeServers => string.Concat(Active.Select(a =>
        $",\"{a.Id}\":{{\"type\":\"http\",\"url\":{JsonSerializer.Serialize(a.Url)},\"headers\":{{{string.Join(",", a.Headers.Select(h => $"{JsonSerializer.Serialize(h.Name)}:\"${{{h.Env}}}\""))}}}}}"));

    public static string ClaudeAllowed => string.Concat(Active.Select(a => ",mcp__" + a.Id));

    public static string CodexServers => string.Concat(Active.Select(a =>
        $", {a.Id} = {{ url = {JsonSerializer.Serialize(a.Url)}, env_http_headers = {{ {string.Join(", ", a.Headers.Select(h => $"{JsonSerializer.Serialize(h.Name)} = \"{h.Env}\""))} }}, startup_timeout_sec = 30 }}"));

    // Composio Tool Router: one session per AgentDeck user gives an MCP URL plus the headers to send with it.
    public static async Task<(string Url, Dictionary<string, string> Headers)> ComposioSessionAsync(string apiKey, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://backend.composio.dev/api/v3.1/tool_router/session")
        {
            Content = new StringContent("""{"user_id":"agentdeck"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-api-key", apiKey);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Composio refused the key ({(int)response.StatusCode}). Check it at dashboard.composio.dev.");
        var mcp = JsonNode.Parse(body)?["mcp"] ?? JsonNode.Parse(body)?["session"]?["mcp"];
        var url = mcp?["url"]?.GetValue<string>() ?? throw new InvalidOperationException("Composio did not return an MCP URL.");
        var headers = (mcp["headers"] as JsonObject)?.ToDictionary(h => h.Key, h => h.Value?.ToString() ?? "") ?? [];
        if (headers.Count == 0) headers["x-api-key"] = apiKey;
        return (url, headers);
    }

    public static bool OnPath(string tool) => ToolPath.Find(tool) is not null;
}
