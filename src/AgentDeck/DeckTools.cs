using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Agents drive AgentDeck's own Terminal and Browser tabs. Codex and Claude start "AgentDeck.exe --mcp" as an MCP
// server over stdio; it forwards each tool call over a per-user named pipe to the open AgentDeck window, which
// runs it where the user can watch. Mode gates (asking before terminal commands in Ask/Plan) live in the window.
internal static class DeckTools
{
    public const string Server = "agentdeck";
    private static readonly string Pipe = "AgentDeck.Tools." + Environment.UserName;
    // Resolve the app, even when this assembly is loaded by a smoke-test host or dotnet.exe.
    private static string Exe => Path.Combine(AppContext.BaseDirectory, "AgentDeck.exe").Replace("\\", "\\\\");

    public static string ClaudeServers => $"\"{Server}\":{{\"command\":\"{Exe}\",\"args\":[\"--mcp\"]}}";
    public static string CodexServer => $"{Server} = {{ command = \"{Exe}\", args = [\"--mcp\"], enabled = true, startup_timeout_sec = 30, tool_timeout_sec = 600 }}";

    private static readonly JsonArray Tools =
    [
        Tool("terminal_run", "Run a PowerShell command in AgentDeck's Terminal tab (the project folder, visible to the user) and return its output. " +
            "In Ask and Plan modes the user approves each command first.",
            """{"type":"object","properties":{"command":{"type":"string"},"timeout_seconds":{"type":"integer","description":"Default 120, max 600."}},"required":["command"]}"""),
        Tool("terminal_read", "Read the last part of AgentDeck's Terminal tab output.",
            """{"type":"object","properties":{"chars":{"type":"integer","description":"Default 4000."}}}"""),
        Tool("browser_open", "Open a URL (or search words) in AgentDeck's Browser tab, wait for it to load, and return the page title and URL.",
            """{"type":"object","properties":{"url":{"type":"string"}},"required":["url"]}"""),
        Tool("browser_read", "Return the visible text of the page open in AgentDeck's Browser tab (title, URL, then text).",
            """{"type":"object","properties":{"max_chars":{"type":"integer","description":"Default 20000."}}}"""),
        Tool("browser_run_js", "Run JavaScript in the page open in AgentDeck's Browser tab and return the JSON result. Use it to click, type, scroll or query the DOM.",
            """{"type":"object","properties":{"script":{"type":"string"}},"required":["script"]}"""),
    ];

    private static JsonObject Tool(string name, string description, string schema) =>
        new() { ["name"] = name, ["description"] = description, ["inputSchema"] = JsonNode.Parse(schema) };

    // ---- window side ----
    public static void Host(Func<string, JsonObject, Task<string>> handle, CancellationToken stop) => _ = Task.Run(async () =>
    {
        while (!stop.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(Pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            try { await pipe.WaitForConnectionAsync(stop); }
            catch (OperationCanceledException) { pipe.Dispose(); return; }
            catch (IOException) { pipe.Dispose(); await Task.Delay(1000, stop); continue; }
            _ = Task.Run(async () =>
            {
                using (pipe)
                {
                    var reader = new StreamReader(pipe, new UTF8Encoding(false));
                    var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                    while (await reader.ReadLineAsync() is string line)
                    {
                        string reply;
                        try
                        {
                            var call = JsonNode.Parse(line)!.AsObject();
                            reply = await handle(call["tool"]!.GetValue<string>(), call["args"] as JsonObject ?? []);
                        }
                        catch (Exception ex) { reply = "Error: " + TextSafety.Clean(ex.Message); }
                        await writer.WriteLineAsync(JsonSerializer.Serialize(reply));
                    }
                }
            });
        }
    });

    // ---- MCP side: AgentDeck.exe --mcp ----
    public static int RunMcp()
    {
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        NamedPipeClientStream? pipe = null;
        StreamReader? fromDeck = null;
        StreamWriter? toDeck = null;
        void Send(JsonNode? id, JsonNode result) => output.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result }.ToJsonString());
        while (input.ReadLine() is string line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonObject request;
            try { request = JsonNode.Parse(line)!.AsObject(); } catch (JsonException) { continue; }
            if (!request.TryGetPropertyValue("id", out var id)) continue;
            switch (request["method"]?.GetValue<string>())
            {
                case "initialize":
                    Send(id, new JsonObject
                    {
                        ["protocolVersion"] = request["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
                        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                        ["serverInfo"] = new JsonObject { ["name"] = Server, ["version"] = "0.3" },
                        ["instructions"] = "These tools drive the Terminal and Browser tabs inside AgentDeck, which the user can see.",
                    });
                    break;
                case "tools/list": Send(id, new JsonObject { ["tools"] = Tools.DeepClone() }); break;
                case "tools/call":
                    string text;
                    var failed = false;
                    try
                    {
                        if (pipe is not { IsConnected: true })
                        {
                            pipe?.Dispose();
                            pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                            pipe.Connect(3000);
                            fromDeck = new StreamReader(pipe, new UTF8Encoding(false));
                            toDeck = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                        }
                        toDeck!.WriteLine(new JsonObject { ["tool"] = request["params"]?["name"]?.GetValue<string>(), ["args"] = request["params"]?["arguments"]?.DeepClone() }.ToJsonString());
                        text = JsonSerializer.Deserialize<string>(fromDeck!.ReadLine() ?? "\"AgentDeck closed the connection.\"")!;
                        failed = text.StartsWith("Error: ", StringComparison.Ordinal);
                    }
                    catch (Exception ex) when (ex is TimeoutException or IOException)
                    {
                        text = "AgentDeck is not open, so its Terminal and Browser are unavailable.";
                        failed = true;
                        pipe?.Dispose();
                        pipe = null;
                    }
                    Send(id, new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed });
                    break;
                case "ping": Send(id, new JsonObject()); break;
                default:
                    output.WriteLine(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" } }.ToJsonString());
                    break;
            }
        }
        return 0;
    }
}
