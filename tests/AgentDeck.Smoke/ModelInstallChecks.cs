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
        var adapter = MainWindow.AdapterVram();
        Check(adapter.Gb >= 0 && (adapter.Gb == 0 || adapter.Gpu is not null), "Registry VRAM fallback names the card it measured, or reports nothing");
    }
}
