using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>stable-diffusion.cpp (sd-cli) for Content Factory: pictures and short clips on a small card, with no server to start.
/// It lives in %AI_STUDIO% or ~/ai-studio: sdcpp\sd-cli.exe, and models\ in ComfyUI's own folder names.</summary>
internal static class LightEngine
{
    internal static string Root { get; set; } = Environment.GetEnvironmentVariable("AI_STUDIO") is { Length: > 0 } set ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ai-studio");
    private static string Exe => Path.Combine(Root, "sdcpp", "sd-cli.exe");
    private static string? Model(string kind, string pattern) => Path.Combine(Root, "models", kind) is var folder && Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern).Order().FirstOrDefault() : null;

    private static string? Checkpoint => Model("checkpoints", "*.safetensors");
    private static (string Unet, string Text, string Vae)? Wan => Model("diffusion_models", "*wan*ti2v*.gguf") is { } unet && Model("text_encoders", "umt5*.gguf") is { } text && Model("vae", "wan2.2*vae*.safetensors") is { } vae ? (unet, text, vae) : null;

    internal static bool Ready(string kind) => File.Exists(Exe) && (kind == "video" ? Wan is not null && ToolPath.Find("ffmpeg") is not null : Checkpoint is not null);

    internal static (int Width, int Height) VideoSize(string aspect) => aspect switch { "9:16" => (480, 832), "1:1" => (640, 640), _ => (832, 480) };

    internal static async Task<(string File, string Maker)> ImageAsync(ImagePrompts p, string? start, double closeness, string folder, Action<string> say, CancellationToken ct)
    {
        const int steps = 26;
        var model = Checkpoint ?? throw new InvalidOperationException("The light engine has no picture model.");
        var anime = model.Contains("animagine", StringComparison.OrdinalIgnoreCase); // the words this model was trained to read as quality
        var (width, height) = p.Size;
        var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        string[] from = start is null ? [] : ["-i", start, "--strength", closeness.ToString(CultureInfo.InvariantCulture)];
        await RunAsync(["-m", model, "-p", p.Positive + (anime ? ", masterpiece, high score, great score, absurdres" : ""), "-n", "lowres, bad anatomy, bad hands, text, extra digits, worst quality, low quality, signature, watermark, blurry, nsfw",
            "-W", $"{width}", "-H", $"{height}", "--steps", $"{steps}", "--cfg-scale", "5", "--sampling-method", "euler_a", "-s", $"{p.Seed}", "--params-backend", "disk", "--mmap", "--vae-tiling", .. from, "-o", file], file, steps, say, ct);
        return (file, ImageGeneration.ComfyLabel(Path.GetFileName(model)));
    }

    internal static async Task<(string File, string Maker)> VideoAsync(VideoPrompts p, string? start, string folder, Action<string> say, CancellationToken ct)
    {
        const int steps = 20;
        var wan = Wan ?? throw new InvalidOperationException("The light engine has no video model.");
        var (width, height) = VideoSize(p.Aspect);
        var raw = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".webm");
        string[] from = start is null ? [] : ["-i", start];
        try
        {
            await RunAsync(["-M", "vid_gen", "--diffusion-model", wan.Unet, "--t5xxl", wan.Text, "--vae", wan.Vae, "-p", p.Positive, "-n", "static, frozen, subtitles, text, watermark, overexposed, worst quality, low quality, deformed, extra fingers, bad hands, morphing, flicker",
                "-W", $"{width}", "-H", $"{height}", "--video-frames", $"{p.Frames}", "--fps", "24", "--steps", $"{steps}", "--cfg-scale", "5", "--sampling-method", "euler", "--flow-shift", "5", "-s", $"{p.Seed}", "--params-backend", "disk", "--mmap",
                "--max-vram", "5", "--attn-type", "off,diffusion=flash", "--vae-tiling", "--temporal-tiling", "--compression-quality", "100", .. from, "-o", raw], raw, steps, say, ct);
            say("Saving the clip");
            var file = Path.ChangeExtension(raw, ".mp4"); // phones and editors open mp4
            var (code, _) = await StartAsync(ToolPath.Find("ffmpeg")!, ["-y", "-v", "error", "-i", raw, "-c:v", "libx264", "-crf", "12", "-pix_fmt", "yuv420p", "-movflags", "+faststart", file], _ => { }, ct);
            if (code != 0 || !File.Exists(file)) throw new InvalidOperationException("The clip was made but could not be saved as an mp4.");
            return (file, "Wan 2.2 5B");
        }
        finally { try { File.Delete(raw); } catch (IOException) { } }
    }

    /// <summary>"12/26 - 3.1s/it" from the sampler. Loading the model and decoding print counts too, so only this render's own step count is read.</summary>
    internal static int? Step(string line, int steps) => Regex.Match(line, @"(\d+)/(\d+)\s+-") is { Success: true } m && int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) == steps ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    private static async Task RunAsync(string[] args, string file, int steps, Action<string> say, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        say("Loading the model");
        await OllamaClient.ReleaseGpuAsync(ct); // a chat model left on a small card leaves no room to draw
        var (code, said) = await StartAsync(Exe, args, line => { if (Step(line, steps) is { } done) say(done < steps ? $"Drawing, step {done} of {steps}" : "Finishing"); }, ct);
        if (code != 0 || !File.Exists(file)) throw new InvalidOperationException("The light engine could not make this: " + (said.Length > 0 ? said : $"it closed with code {code}"));
    }

    // Both pipes are read as they fill. Progress lines end in a bare carriage return, which ReadLine also splits on.
    internal static async Task<(int Code, string Said)> StartAsync(string exe, string[] args, Action<string> line, CancellationToken ct, string folder = "")
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = folder, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = ProcessJob.Start(start) ?? throw new InvalidOperationException($"{Path.GetFileNameWithoutExtension(exe)} did not start.");
        process.StandardInput.Close();
        var errors = new Queue<string>();
        async Task Read(StreamReader from)
        {
            while (await from.ReadLineAsync(CancellationToken.None) is { } text)
            {
                line(text);
                if (text.Contains("error", StringComparison.OrdinalIgnoreCase)) { errors.Enqueue(text.Trim()); if (errors.Count > 3) errors.Dequeue(); }
            }
        }
        var reading = Task.WhenAll(Read(process.StandardOutput), Read(process.StandardError));
        try { await process.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); } catch (InvalidOperationException) { } throw; }
        await reading;
        return (process.ExitCode, string.Join(" ", errors));
    }
}
