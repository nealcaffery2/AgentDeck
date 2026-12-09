using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Factory's droid CLI, one-shot and read-only (no --auto): the same pattern as the Codex and Claude adapters.
internal static class DroidClient
{
    public static async Task<AgentResult> RunAsync(string workspace, string prompt, Action<string> delta, CancellationToken ct)
    {
        if (ToolPath.Find("droid") is null)
            throw new InvalidOperationException("Factory droid is not installed. In PowerShell: irm https://app.factory.ai/cli/windows | iex, then droid to sign in.");
        var file = Path.Combine(Path.GetTempPath(), $"agentdeck-droid-{Guid.NewGuid():N}.md");
        await File.WriteAllTextAsync(file, prompt, ct); // a file, not an argument: prompts outgrow the command line
        try
        {
            using var cli = new ProviderProcess("droid", workspace, ["exec", "-o", "text", "-f", file]);
            var text = new StringBuilder();
            while (await cli.ReadLineAsync(ct) is string line)
            {
                text.AppendLine(line);
                delta(line + "\n");
            }
            if (await cli.ExitAsync(ct) != 0)
                throw await cli.FailureAsync("Factory droid", ct);
            return new AgentResult(text.ToString().Trim(), null, null);
        }
        finally { File.Delete(file); }
    }
}

// Hermes Agent (Nous Research) through its gateway's OpenAI-compatible API on 127.0.0.1:8642.
// AgentDeck starts the gateway itself when the hermes CLI is installed, with a key only it knows.
internal static class HermesClient
{
    private const string Base = "http://127.0.0.1:8642/v1/";
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static Process? gateway;

    public static string KeyFile { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "hermes.key");

    private static string Key()
    {
        if (File.Exists(KeyFile)) return File.ReadAllText(KeyFile).Trim();
        var key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
        File.WriteAllText(KeyFile, key);
        return key;
    }

    private static async Task<bool> UpAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Base + "models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key());
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(2000);
            using var response = await Http.SendAsync(request, timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return false; }
    }

    private static async Task EnsureGatewayAsync(CancellationToken ct)
    {
        if (await UpAsync(ct)) return;
        var exe = ToolPath.Find("hermes") ?? throw new InvalidOperationException(
            "Hermes Agent is not installed. Install it from hermesagent.com (Windows: the PowerShell one-liner), then point it at Ollama with hermes model.");
        if (gateway is not { HasExited: false })
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("gateway");
            start.Environment["API_SERVER_ENABLED"] = "true";
            start.Environment["API_SERVER_KEY"] = Key();
            gateway = Process.Start(start);
            gateway?.BeginOutputReadLine();
            gateway?.BeginErrorReadLine();
        }
        for (var i = 0; i < 40 && !await UpAsync(ct); i++)
            await Task.Delay(500, ct);
        if (!await UpAsync(ct))
            throw new InvalidOperationException("Hermes did not start its API server on port 8642. If a Hermes gateway already runs with its own API_SERVER_KEY, stop it so AgentDeck can start one.");
    }

    public static async Task<AgentResult> RunAsync(string prompt, Action<string> delta, CancellationToken ct)
    {
        await EnsureGatewayAsync(ct);
        var body = new JsonObject
        {
            ["model"] = "hermes-agent",
            ["stream"] = true,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = prompt }),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Base + "chat/completions") { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key());
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var detail = TextSafety.Clean(await response.Content.ReadAsStringAsync(ct));
            throw new InvalidOperationException($"Hermes answered {(int)response.StatusCode}: {detail[..Math.Min(300, detail.Length)]}");
        }
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var text = new StringBuilder();
        while (await reader.ReadLineAsync(ct) is string line)
        {
            if (!line.StartsWith("data:")) continue; // skips event: lines such as hermes.tool.progress
            var data = line[5..].Trim();
            if (data == "[DONE]") break;
            try
            {
                if (JsonNode.Parse(data)?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>() is { Length: > 0 } chunk)
                {
                    text.Append(chunk);
                    delta(chunk);
                }
            }
            catch (JsonException) { }
        }
        return new AgentResult(text.ToString(), null, null);
    }
}
