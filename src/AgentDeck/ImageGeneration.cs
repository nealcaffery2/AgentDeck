using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AgentDeck;

internal sealed record ImageProvider(bool On = false, string Url = "", string Model = "", string ProtectedKey = "");
internal static class ImageGeneration
{
    public static async Task<string> GenerateAsync(ImageProvider provider, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler = null, string? model = null)
    {
        if (prompt.Trim().Length is < 1 or > 12000) throw new InvalidOperationException("Image prompts must contain 1 to 12,000 characters.");
        if (provider.On && ComputeDevices.Endpoint(provider.Url) is { } endpoint && (endpoint is { IsLoopback: true, Port: 8188 } || await IsComfyAsync(endpoint, handler, ct)))
            return await ComfyAsync(endpoint, model is { Length: > 0 } and not "auto" ? model : provider.Model, prompt.Trim(), folder, ct, handler);
        if (!provider.On || provider.Model.Length == 0) throw new InvalidOperationException("Configure and enable an image provider in Settings first.");
        using var client = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }, handler is null) { BaseAddress = ComputeDevices.Endpoint(provider.Url), Timeout = TimeSpan.FromMinutes(4) };
        if (provider.ProtectedKey.Length > 0) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Connectors.Unprotect(provider.ProtectedKey));
        // gpt-image models always return base64 and reject response_format; DALL-E and most compatible servers need it to send base64.
        object body = provider.Model.StartsWith("gpt-image", StringComparison.OrdinalIgnoreCase)
            ? new { model = provider.Model, prompt, n = 1 } : new { model = provider.Model, prompt, n = 1, response_format = "b64_json" };
        using var request = new HttpRequestMessage(HttpMethod.Post, "images/generations") { Content = JsonContent.Create(body) };
        HttpResponseMessage sent;
        try { sent = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException ex) { throw new InvalidOperationException($"Could not reach the image provider at {client.BaseAddress}: {TextSafety.Clean(ex.Message)}"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException("The image provider did not answer in 4 minutes. Try again, or pick a faster model."); }
        using var response = sent;
        if (!response.IsSuccessStatusCode)
        {
            var detail = TextSafety.Clean((await ReadPrefixAsync(response.Content, 4096, ct)).Trim());
            throw new InvalidOperationException($"Image provider returned {(int)response.StatusCode}. Check the endpoint, model and account." + (detail.Length > 0 ? " It said: " + (detail.Length > 300 ? detail[..300] : detail) : ""));
        }
        using var buffer = new MemoryStream();
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var bytes = new byte[16384]; int count;
            while ((count = await stream.ReadAsync(bytes, ct)) > 0)
            {
                if (buffer.Length + count > 28 * 1024 * 1024) throw new InvalidOperationException("Generated image exceeds the 20 MB limit.");
                buffer.Write(bytes, 0, count);
            }
        }
        catch (HttpRequestException ex) { throw new InvalidOperationException("The image provider dropped the connection while sending the image: " + TextSafety.Clean(ex.Message)); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException("The image provider did not finish sending the image in 4 minutes. Try again."); }
        using var json = JsonDocument.Parse(buffer.ToArray());
        var encoded = json.RootElement.Get("data").Items().FirstOrDefault().Str("b64_json") ?? throw new InvalidOperationException("The image provider must return base64 image data.");
        var png = Convert.FromBase64String(encoded);
        if (png.Length > 20 * 1024 * 1024 || png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidOperationException("The provider did not return a supported PNG image.");
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(path, png, ct); return path;
    }

    // Error and probe bodies are only shown or sniffed, so read a capped prefix: a huge or endless body cannot fill memory.
    private static async Task<string> ReadPrefixAsync(HttpContent content, int max, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        var buffer = new byte[max]; var total = 0; int read;
        while (total < max && (read = await stream.ReadAsync(buffer.AsMemory(total, max - total), ct)) > 0) total += read;
        return System.Text.Encoding.UTF8.GetString(buffer, 0, total);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Uri, (bool Comfy, DateTime At)> ComfySeen = new();

    /// <summary>ComfyUI on any port: GET /system_stats answers with its "system" and "devices". A hit is remembered for 10 minutes per
    /// address, a miss for 20 seconds so starting ComfyUI and asking again is picked up.</summary>
    internal static async Task<bool> IsComfyAsync(Uri server, HttpMessageHandler? handler, CancellationToken ct)
    {
        if (handler is null && ComfySeen.TryGetValue(server, out var seen) && DateTime.UtcNow - seen.At < (seen.Comfy ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(20))) return seen.Comfy;
        var comfy = false;
        try
        {
            using var client = new HttpClient(handler ?? new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }, handler is null) { BaseAddress = server, Timeout = TimeSpan.FromSeconds(3) };
            using var response = await client.GetAsync("system_stats", HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode)
            {
                // A real /system_stats answer is a few KB; anything cut off at 64 KB fails to parse and reads as "not ComfyUI".
                using var stats = JsonDocument.Parse(await ReadPrefixAsync(response.Content, 64 * 1024, ct));
                comfy = stats.RootElement.Get("system").ValueKind == JsonValueKind.Object && stats.RootElement.Get("devices").ValueKind == JsonValueKind.Array;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || ex is TaskCanceledException && !ct.IsCancellationRequested) { }
        if (handler is null) ComfySeen[server] = (comfy, DateTime.UtcNow);
        return comfy;
    }

    // ComfyUI keeps a model in graphics memory after a job. Freeing it after every image made each image in a batch reload it from disk,
    // so the free waits for a short idle gap per server and never fires while a render there is running. 15 seconds covers back-to-back
    // images in a batch; a longer gap reloads the model once, which is the price of handing VRAM back quickly to a local chat model.
    private static readonly TimeSpan IdleFree = TimeSpan.FromSeconds(15);
    private sealed class ComfyIdle { public int Active; public CancellationTokenSource? Pending; }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Uri, ComfyIdle> Idle = new();

    private static void RenderStarted(Uri server)
    {
        var state = Idle.GetOrAdd(server, _ => new ComfyIdle());
        lock (state) { state.Active++; state.Pending?.Cancel(); state.Pending = null; }
    }

    private static void RenderEnded(Uri server)
    {
        var state = Idle.GetOrAdd(server, _ => new ComfyIdle());
        var next = new CancellationTokenSource();
        lock (state)
        {
            if (--state.Active > 0) return;
            state.Active = 0; state.Pending?.Cancel(); state.Pending = next;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(IdleFree, next.Token);
                lock (state) { if (state.Active > 0 || state.Pending != next) return; state.Pending = null; }
                using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = server, Timeout = TimeSpan.FromSeconds(30) };
                (await client.PostAsJsonAsync("free", new { unload_models = true, free_memory = true })).Dispose();
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException) { }
        });
    }

    /// <summary>ComfyUI on this PC (its default port 8188), so images are free and local. The model picks the graph:
    /// FLUX 3 Klein by default (fast, photoreal), Ideogram 4.6 for words in the image, FLUX.1 schnell, or any SDXL checkpoint file.
    /// Local chat models leave the GPU first and ComfyUI frees it after, since a 12 GB card holds one of them at a time.</summary>
    internal static async Task<string> ComfyAsync(Uri server, string model, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        if (handler is not null) return await ComfyRenderAsync(server, model, prompt, folder, ct, handler);
        RenderStarted(server); // holds off any pending /free while this job runs
        try { return await ComfyRenderAsync(server, model, prompt, folder, ct, null); }
        finally { RenderEnded(server); }
    }

    private static async Task<string> ComfyRenderAsync(Uri server, string model, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler)
    {
        using var client = new HttpClient(handler ?? new SocketsHttpHandler { UseProxy = false }, handler is null) { BaseAddress = server, Timeout = TimeSpan.FromSeconds(30) };
        if (handler is null) await OllamaClient.ReleaseGpuAsync(); // cheap when no chat model is loaded: one local "what is loaded" call
        var graph = JsonSerializer.SerializeToNode(ComfyGraph(model, prompt, Random.Shared.NextInt64(1, 1L << 48)));
        HttpResponseMessage queued;
        try { queued = await client.PostAsJsonAsync("prompt", new { prompt = graph }, ct); }
        catch (HttpRequestException) { throw new InvalidOperationException($"ComfyUI is not answering at {server}. Start it (run_nvidia_gpu.bat in the ComfyUI folder) and ask again."); }
        using (queued)
        {
            var body = await queued.Content.ReadAsStringAsync(ct);
            if (!queued.IsSuccessStatusCode) throw new InvalidOperationException($"ComfyUI refused the image job ({(int)queued.StatusCode}). Check that the model's files are in ComfyUI's models folders: " + TextSafety.Clean(body.Length > 300 ? body[..300] : body));
            var id = JsonDocument.Parse(body).RootElement.Str("prompt_id") ?? throw new InvalidOperationException("ComfyUI did not return a job id.");
            for (var wait = 0; wait < 1800; wait++) // the first image after a start loads the model from disk
            {
                await Task.Delay(handler is null ? 1000 : 1, ct);
                using var history = JsonDocument.Parse(await client.GetStringAsync("history/" + id, ct));
                if (history.RootElement.Get(id) is not { ValueKind: JsonValueKind.Object } job) continue;
                if (job.Get("status").Str("status_str") == "error") throw new InvalidOperationException("ComfyUI failed to render the image. Its console shows why.");
                var image = job.Get("outputs").Get("9").Get("images").Items().FirstOrDefault();
                if (image.Str("filename") is not { } name) continue;
                var png = await client.GetByteArrayAsync($"view?filename={Uri.EscapeDataString(name)}&subfolder={Uri.EscapeDataString(image.Str("subfolder") ?? "")}&type={Uri.EscapeDataString(image.Str("type") ?? "output")}", ct);
                Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
                await File.WriteAllBytesAsync(path, png, ct); return path;
            }
            throw new InvalidOperationException("ComfyUI did not finish the image within 30 minutes.");
        }
    }

    internal static string ComfyFamily(string model) => model.ToLowerInvariant() switch
    {
        var m when m.Contains("ideogram") => "ideogram",
        var m when m.Contains("schnell") || m.Contains("flux1") || m.Contains("flux-1") => "flux-schnell",
        var m when m.Contains("sdxl") || m.Contains("sd_xl") || m.EndsWith(".safetensors") && !m.Contains("flux") && !m.Contains("klein") => "sdxl",
        _ => "klein",
    };

    // Node graphs follow each model's own ComfyUI workflow and recommended sampler settings.
    internal static Dictionary<string, object> ComfyGraph(string model, string prompt, long seed)
    {
        const int size = 1024;
        static object[] At(string node, int slot = 0) => [node, slot];
        var family = ComfyFamily(model);
        var graph = new Dictionary<string, object>
        {
            ["5"] = new { class_type = family switch { "sdxl" => "EmptyLatentImage", "flux-schnell" => "EmptySD3LatentImage", _ => "EmptyFlux2LatentImage" }, inputs = new { width = size, height = size, batch_size = 1 } },
            ["9"] = new { class_type = "SaveImage", inputs = new { filename_prefix = "agentdeck", images = At("8") } },
        };
        object Sampler(int steps, double cfg, string sampler, string scheduler, object model) => new { class_type = "KSampler", inputs = new { seed, steps, cfg, sampler_name = sampler, scheduler, denoise = 1.0,
            model, positive = At("6"), negative = At("7"), latent_image = At("5") } };
        if (family == "sdxl")
        {
            graph["1"] = new { class_type = "CheckpointLoaderSimple", inputs = new { ckpt_name = model.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase) ? model : "sd_xl_base_1.0.safetensors" } };
            graph["6"] = new { class_type = "CLIPTextEncode", inputs = new { text = prompt, clip = At("1", 1) } };
            graph["7"] = new { class_type = "CLIPTextEncode", inputs = new { text = "blurry, low quality, watermark, text, deformed", clip = At("1", 1) } };
            graph["10"] = Sampler(28, 6.0, "dpmpp_2m", "karras", At("1"));
            graph["8"] = new { class_type = "VAEDecode", inputs = new { samples = At("10"), vae = At("1", 2) } };
            return graph;
        }
        graph["6"] = new { class_type = "CLIPTextEncode", inputs = new { text = prompt, clip = At("2") } };
        graph["8"] = new { class_type = "VAEDecode", inputs = new { samples = At("10"), vae = At("3") } };
        switch (family)
        {
            case "ideogram": // 12 steps, no guidance (Ideogram's V4_6_TURBO_12 preset)
                graph["1"] = new { class_type = "UNETLoader", inputs = new { unet_name = "ideogram_4.6_int8_convrot.safetensors", weight_dtype = "default" } };
                graph["2"] = new { class_type = "CLIPLoader", inputs = new { clip_name = "qwen3vl_8b_int8_convrot.safetensors", type = "ideogram4" } };
                graph["3"] = new { class_type = "VAELoader", inputs = new { vae_name = "flux2-vae.safetensors" } };
                graph["11"] = new { class_type = "BasicGuider", inputs = new { model = At("1"), conditioning = At("6") } };
                graph["12"] = new { class_type = "KSamplerSelect", inputs = new { sampler_name = "euler" } };
                graph["13"] = new { class_type = "RandomNoise", inputs = new { noise_seed = seed } };
                graph["14"] = new { class_type = "Ideogram4Scheduler", inputs = new { steps = 12, width = size, height = size, mu = 1.25, std = 2.25 } };
                graph["10"] = new { class_type = "SamplerCustomAdvanced", inputs = new { noise = At("13"), guider = At("11"), sampler = At("12"), sigmas = At("14"), latent_image = At("5") } };
                break;
            case "flux-schnell": // 4 steps, no guidance; weights cast to fp8 so the 12B model fits beside the encoders
                graph["1"] = new { class_type = "UNETLoader", inputs = new { unet_name = "flux1-schnell.safetensors", weight_dtype = "fp8_e4m3fn" } };
                graph["2"] = new { class_type = "DualCLIPLoader", inputs = new { clip_name1 = "clip_l.safetensors", clip_name2 = "t5xxl_fp8_e4m3fn.safetensors", type = "flux" } };
                graph["3"] = new { class_type = "VAELoader", inputs = new { vae_name = "ae.safetensors" } };
                graph["7"] = new { class_type = "CLIPTextEncode", inputs = new { text = "", clip = At("2") } };
                graph["10"] = Sampler(4, 1.0, "euler", "simple", At("1"));
                break;
            default: // FLUX 3 Klein distilled: 16 steps, no guidance, shift log(16)
                graph["1"] = new { class_type = "UNETLoader", inputs = new { unet_name = "flux3-image-klein-nvfp4.safetensors", weight_dtype = "default" } };
                graph["2"] = new { class_type = "CLIPLoader", inputs = new { clip_name = "qwen3vl_4b_int8_convrot.safetensors", type = "flux3" } };
                graph["3"] = new { class_type = "VAELoader", inputs = new { vae_name = "flux2-vae.safetensors" } };
                graph["4"] = new { class_type = "ModelSamplingFlux", inputs = new { model = At("1"), max_shift = Math.Log(16), base_shift = Math.Log(16), width = size, height = size } };
                graph["7"] = new { class_type = "CLIPTextEncode", inputs = new { text = "", clip = At("2") } };
                graph["10"] = Sampler(16, 1.0, "euler", "simple", At("4"));
                break;
        }
        return graph;
    }
}
