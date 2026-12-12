using AgentDeck;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

internal static class ModelInstallChecks
{
    private sealed class StreamFixture(string text) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Post || request.RequestUri?.AbsolutePath != "/api/pull") throw new InvalidOperationException("Wrong model download request.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/x-ndjson") });
        }
    }
    private static void Check(bool pass, string text) { if (!pass) throw new InvalidOperationException(text); Console.WriteLine("PASS: " + text); }
    internal static async Task RunAsync()
    {
        using var client = new HttpClient(new StreamFixture("{\"status\":\"pulling\",\"total\":100,\"completed\":40}\n{\"status\":\"success\"}\n")) { BaseAddress = new Uri("http://fixture.invalid/") };
        var progress = new List<string>(); await OllamaClient.PullAsync("hf.co/example/model:Q4_K_M", progress.Add, CancellationToken.None, client);
        Check(progress.Any(p => p.Contains("40%")) && progress.Last() == "success", "Model download streams progress and requires Ollama's success acknowledgement");
        using var broken = new HttpClient(new StreamFixture("{\"status\":\"pulling\"}\n")) { BaseAddress = client.BaseAddress };
        var rejected = false;
        try { await OllamaClient.PullAsync("fixture", _ => { }, CancellationToken.None, broken); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "A disconnected model download is not marked ready");
        using var tree = JsonDocument.Parse("""[{"path":"model-Q4_K_M-00001-of-00002.gguf","size":1000000000},{"path":"empty-Q8_0.gguf","size":0}]""");
        Check(MainWindow.Quants(tree.RootElement).Length == 0, "Missing GGUF shards and unknown file sizes cannot produce a false PC-fit rating");
        Check(MainWindow.Fit(5_000_000_000, new Hardware(32, 24, "Busy GPU", 2, 0)) == "Too big for this PC", "PC fit accounts for currently available memory, including a fully occupied GPU");
        Check(MainWindow.Fit(0, new Hardware(32, 24, "GPU")) == "Size unavailable", "Unknown model size is never presented as fitting this PC");
        Check(MainWindow.Goals.Any(g => g.Label == "Uncensored" && g.Tag is null) && MainWindow.Goals.Count(g => g.Tag is not null) >= 6, "Model search offers uncensored chat models and image, video and audio jobs");
        Check(!HermesClient.HermesFits(new LocalModel("qwen3-vl:8b", ["completion", "tools"], Bytes: 6_100_000_000), 12) && HermesClient.HermesFits(new LocalModel("qwen3:4b", ["completion", "tools"], Bytes: 2_600_000_000), 12),
            "Hermes' 64K context is only used when it fits the GPU, so an 8B model on a 12 GB card is not spilled to the CPU");
        Check(LocalServers.Size("qwen4-35b-a3b") == 35 && LocalServers.Size("nanbeige4.3-3b") == 3 && LocalServers.Size("inkling-2-mini") == 0, "LM Studio model sizes are read from their names");
        Check(TaskNeeds.Analyze("make an audio file of a voice saying welcome to Home Pros", null, false).Speech, "Asking for a spoken audio file offers the voice tool");
        Check(MainWindow.Doing("browser_open", new System.Text.Json.Nodes.JsonObject { ["url"] = "https://www.youtube.com/watch?v=x" }) == "Opening youtube.com"
            && MainWindow.Doing("browser_read", []) == "Reading the page", "The working line says what the agent is doing");
        var adapter = MainWindow.AdapterVram();
        Check(adapter.Gb >= 0 && (adapter.Gb == 0 || adapter.Gpu is not null), "Registry VRAM fallback names the card it measured, or reports nothing");
    }
}
