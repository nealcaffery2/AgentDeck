using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AgentDeck;

internal sealed record ImageProvider(bool On = false, string Url = "", string Model = "", string ProtectedKey = "");
internal static class ImageGeneration
{
    public static async Task<string> GenerateAsync(ImageProvider provider, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        if (!provider.On || provider.Model.Length == 0) throw new InvalidOperationException("Configure and enable an image provider in Settings first.");
        if (prompt.Trim().Length is < 1 or > 12000) throw new InvalidOperationException("Image prompts must contain 1 to 12,000 characters.");
        if (ComputeDevices.Endpoint(provider.Url) is { IsLoopback: true, Port: 8188 } comfy) return await ComfyAsync(comfy, provider.Model, prompt.Trim(), folder, ct, handler);
        using var client = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }, handler is null) { BaseAddress = ComputeDevices.Endpoint(provider.Url), Timeout = TimeSpan.FromMinutes(4) };
        if (provider.ProtectedKey.Length > 0) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Connectors.Unprotect(provider.ProtectedKey));
        using var request = new HttpRequestMessage(HttpMethod.Post, "images/generations") { Content = JsonContent.Create(new { model = provider.Model, prompt, n = 1, response_format = "b64_json" }) };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Image provider returned {(int)response.StatusCode}. Check the endpoint, model and account.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(); var bytes = new byte[16384]; int count;
        while ((count = await stream.ReadAsync(bytes, ct)) > 0)
        {
            if (buffer.Length + count > 28 * 1024 * 1024) throw new InvalidOperationException("Generated image exceeds the 20 MB limit.");
            buffer.Write(bytes, 0, count);
        }
        using var json = JsonDocument.Parse(buffer.ToArray());
        var encoded = json.RootElement.Get("data").Items().FirstOrDefault().Str("b64_json") ?? throw new InvalidOperationException("The image provider must return base64 image data.");
        var png = Convert.FromBase64String(encoded);
        if (png.Length > 20 * 1024 * 1024 || png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidOperationException("The provider did not return a supported PNG image.");
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(path, png, ct); return path;
    }

    /// <summary>ComfyUI on this PC (its default port 8188): a plain text-to-image graph on the checkpoint named as the model, so the image is free and local.
    /// Local chat models leave the GPU first and ComfyUI frees it after, since a 12 GB card holds one of them at a time.</summary>
    internal static async Task<string> ComfyAsync(Uri server, string checkpoint, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        using var client = new HttpClient(handler ?? new SocketsHttpHandler { UseProxy = false }, handler is null) { BaseAddress = server, Timeout = TimeSpan.FromSeconds(30) };
        if (handler is null) await OllamaClient.ReleaseGpuAsync();
        var graph = JsonSerializer.SerializeToNode(new Dictionary<string, object>
        {
            ["4"] = new { class_type = "CheckpointLoaderSimple", inputs = new { ckpt_name = checkpoint.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) ? checkpoint : "sd_xl_base_1.0.safetensors" } },
            ["5"] = new { class_type = "EmptyLatentImage", inputs = new { width = 1024, height = 1024, batch_size = 1 } },
            ["6"] = new { class_type = "CLIPTextEncode", inputs = new { text = prompt, clip = new object[] { "4", 1 } } },
            ["7"] = new { class_type = "CLIPTextEncode", inputs = new { text = "blurry, low quality, watermark, text, deformed", clip = new object[] { "4", 1 } } },
            ["3"] = new { class_type = "KSampler", inputs = new { seed = Random.Shared.NextInt64(1, 1L << 48), steps = 28, cfg = 6.0, sampler_name = "dpmpp_2m", scheduler = "karras", denoise = 1.0,
                model = new object[] { "4", 0 }, positive = new object[] { "6", 0 }, negative = new object[] { "7", 0 }, latent_image = new object[] { "5", 0 } } },
            ["8"] = new { class_type = "VAEDecode", inputs = new { samples = new object[] { "3", 0 }, vae = new object[] { "4", 2 } } },
            ["9"] = new { class_type = "SaveImage", inputs = new { filename_prefix = "agentdeck", images = new object[] { "8", 0 } } },
        });
        HttpResponseMessage queued;
        try { queued = await client.PostAsJsonAsync("prompt", new { prompt = graph }, ct); }
        catch (HttpRequestException) { throw new InvalidOperationException("ComfyUI is not running on port 8188. Start it (run_nvidia_gpu.bat in the ComfyUI folder) and ask again."); }
        using (queued)
        {
            var body = await queued.Content.ReadAsStringAsync(ct);
            if (!queued.IsSuccessStatusCode) throw new InvalidOperationException($"ComfyUI refused the image job ({(int)queued.StatusCode}). Check that the model in Settings is a checkpoint ComfyUI lists: " + TextSafety.Clean(body.Length > 300 ? body[..300] : body));
            var id = JsonDocument.Parse(body).RootElement.Str("prompt_id") ?? throw new InvalidOperationException("ComfyUI did not return a job id.");
            for (var wait = 0; wait < 600; wait++)
            {
                await Task.Delay(handler is null ? 1000 : 1, ct);
                using var history = JsonDocument.Parse(await client.GetStringAsync("history/" + id, ct));
                if (history.RootElement.Get(id) is not { ValueKind: JsonValueKind.Object } job) continue;
                if (job.Get("status").Str("status_str") == "error") throw new InvalidOperationException("ComfyUI failed to render the image. Its console shows why.");
                var image = job.Get("outputs").Get("9").Get("images").Items().FirstOrDefault();
                if (image.Str("filename") is not { } name) continue;
                var png = await client.GetByteArrayAsync($"view?filename={Uri.EscapeDataString(name)}&subfolder={Uri.EscapeDataString(image.Str("subfolder") ?? "")}&type={Uri.EscapeDataString(image.Str("type") ?? "output")}", ct);
                try { (await client.PostAsJsonAsync("free", new { unload_models = true, free_memory = true }, ct)).Dispose(); } catch (HttpRequestException) { }
                Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
                await File.WriteAllBytesAsync(path, png, ct); return path;
            }
            throw new InvalidOperationException("ComfyUI did not finish the image within 10 minutes.");
        }
    }
}
