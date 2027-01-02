using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace AgentDeck;

/// <summary>A set of model files a rented machine downloads before it can make one kind of shot. Folder is ComfyUI's models folder.</summary>
internal sealed record VastPack(string Id, string Repo, string Prefix, (string File, double Gb)[] Files);
/// <summary>A machine for rent, with what its internet costs and how fast it is: the models are 16 to 70 GB.</summary>
internal sealed record VastOffer(GpuOffer Offer, double Mbps, double PerGb);
/// <summary>What a batch should cost, and the most it may: AgentDeck stops the machine there.</summary>
internal sealed record VastQuote(double Estimate, double Max, int SetupMinutes, int ShotMinutes);
/// <summary>One machine's time on the bill. Extra is its download cost.</summary>
internal sealed record VastRun(string Id, DateTimeOffset Started, double PerHour, double Extra, DateTimeOffset? Ended = null)
{
    public double Cost(DateTimeOffset now) => Math.Max(0, ((Ended ?? now) - Started).TotalHours) * PerHour + Extra;
}
/// <summary>What the user agreed to spend on the shots now in line, and the machines rented for them.</summary>
internal sealed record VastBudget(double Allowed, VastRun[] Runs)
{
    public double Spent(DateTimeOffset now) => Runs.Sum(r => r.Cost(now));
}

/// <summary>Content Factory on a rented Vast.ai RTX 5090: which models, what it costs, how the machine is set up, and the ComfyUI graphs.
/// Vast's own ComfyUI image puts its token-checking HTTPS proxy in front of ComfyUI, as for the Ollama rentals (GpuRental).</summary>
internal static class VastStudio
{
    internal const string Image = "vastai/comfy:v0.50.0-cuda-12.9-py312";
    private const double ImageGb = 10.1;
    /// <summary>The machine stays this long after the last shot, so a second try does not pay for setup again.</summary>
    internal static TimeSpan Linger { get; set; } = TimeSpan.FromMinutes(5);

    internal static readonly VastPack[] Packs =
    [
        new("klein", "Comfy-Org/Flux-2-Klein-4B", "split_files/", [("diffusion_models/flux-2-klein-4b.safetensors", 7.75), ("text_encoders/qwen_3_4b.safetensors", 8.04), ("vae/flux2-vae.safetensors", 0.34)]),
        new("wan-words", "Comfy-Org/Wan_2.2_ComfyUI_Repackaged", "split_files/", [("diffusion_models/wan2.2_t2v_high_noise_14B_fp8_scaled.safetensors", 14.29), ("diffusion_models/wan2.2_t2v_low_noise_14B_fp8_scaled.safetensors", 14.29),
            ("loras/wan2.2_t2v_lightx2v_4steps_lora_v1.1_high_noise.safetensors", 1.23), ("loras/wan2.2_t2v_lightx2v_4steps_lora_v1.1_low_noise.safetensors", 1.23), ("text_encoders/umt5_xxl_fp8_e4m3fn_scaled.safetensors", 6.74), ("vae/wan_2.1_vae.safetensors", 0.25)]),
        new("wan-picture", "Comfy-Org/Wan_2.2_ComfyUI_Repackaged", "split_files/", [("diffusion_models/wan2.2_i2v_high_noise_14B_fp8_scaled.safetensors", 14.29), ("diffusion_models/wan2.2_i2v_low_noise_14B_fp8_scaled.safetensors", 14.29),
            ("loras/wan2.2_i2v_lightx2v_4steps_lora_v1_high_noise.safetensors", 1.23), ("loras/wan2.2_i2v_lightx2v_4steps_lora_v1_low_noise.safetensors", 1.23), ("text_encoders/umt5_xxl_fp8_e4m3fn_scaled.safetensors", 6.74), ("vae/wan_2.1_vae.safetensors", 0.25)]),
        new("h3", "Comfy-Org/MiniMax-H3", "", [("diffusion_models/minimax_h3_fl2va_pruned_int8_convrot.safetensors", 20.97), ("text_encoders/qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors", 15.69), ("vae/minimax_h3_video_vae_int8_convrot.safetensors", 2.81),
            ("vae/minimax_h3_audio_vae_fp32.safetensors", 0.61), ("loras/minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors", 1.96)]),
    ];

    internal static readonly (string Id, string Name, string Kind)[] Engines = [("vast|klein", "FLUX.2 Klein", "image"), ("vast|wan", "Wan 2.2 14B", "video"), ("vast|h3", "MiniMax H3", "video")];
    internal static string Name(string engine) => Engines.First(e => e.Id == engine).Name;
    internal static bool Makes(string engine, string kind) => Engines.Any(e => e.Id == engine && e.Kind == kind);
    internal static string PackFor(string engine, bool picture) => engine switch { "vast|klein" => "klein", "vast|h3" => "h3", _ => picture ? "wan-picture" : "wan-words" };
    /// <summary>The lengths each model was trained on. Wan loops past five seconds; H3 starts at five.</summary>
    internal static int Seconds(string engine, int asked) => engine == "vast|wan" ? Math.Min(asked, 5) : engine == "vast|h3" ? Math.Max(asked, 5) : asked;
    // ponytail: rough on purpose and on the high side (H3's own 5 s benchmark on a 5090 is 247 s without its speed-up). Replace with measured times after the first real rental.
    internal static double ShotSeconds(string engine, int seconds) => engine switch { "vast|klein" => 10, "vast|h3" => 50.0 * seconds, _ => 24.0 * seconds };

    private static (string Url, string To, double Gb)[] Downloads(IEnumerable<string> packs) => [.. packs.Distinct().Select(id => Packs.First(p => p.Id == id))
        .SelectMany(p => p.Files.Select(f => ($"https://huggingface.co/{p.Repo}/resolve/main/{p.Prefix}{f.File}", "/workspace/ComfyUI/models/" + f.File, f.Gb))).DistinctBy(f => f.Item2)];
    internal static double Gb(IEnumerable<string> packs) => Downloads(packs).Sum(f => f.Gb);
    private static int Disk(IEnumerable<string> packs) => (int)Math.Ceiling(Gb(packs) + 40);

    /// <summary>RTX 5090s with enough memory and internet for these models. Machines in mainland China are left out: they cannot reach the site the models come from.</summary>
    internal static Dictionary<string, object> OfferQuery(IEnumerable<string> packs)
    {
        var query = GpuRental.VastOfferQuery(31, "RTX 5090", false);
        query["cuda_max_good"] = new { gte = 12.9 }; query["inet_down"] = new { gte = 800 }; query["reliability2"] = new { gte = 0.98 }; query["cpu_ram"] = new { gte = 60000 };
        query["disk_space"] = new { gte = Disk(packs) }; query["allocated_storage"] = Disk(packs);
        return query;
    }

    internal static VastOffer[] ParseOffers(JsonNode? reply)
    {
        static double Number(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;
        if (reply?["offers"] is not JsonArray rows) throw new InvalidOperationException("Vast.ai returned an invalid offers response.");
        return [.. rows.OfType<JsonObject>().Where(o => o["id"] is not null && Number(o["dph_total"]) > 0 && Number(o["inet_down"]) > 0 && !(o["geolocation"]?.ToString() ?? "").Trim().EndsWith("CN", StringComparison.Ordinal))
            .Select(o => new VastOffer(new("Vast.ai", o["id"]!.ToString(), o["gpu_name"]?.ToString() ?? "GPU", Number(o["gpu_ram"]) / 1024, Number(o["dph_total"]), "", o["geolocation"]?.ToString() ?? ""), Number(o["inet_down"]), Number(o["inet_down_cost"])))];
    }

    /// <summary>packs is empty when the machine is already up with the models on it.</summary>
    internal static VastQuote Quote(VastOffer offer, string[] packs, IEnumerable<(string Engine, int Seconds)> shots)
    {
        var gb = packs.Length == 0 ? 0 : ImageGb + Gb(packs);
        // Half the advertised speed: disks and the download site are slower than the line.
        var setup = packs.Length == 0 ? 0 : 5 + gb * 8000 / (Math.Min(offer.Mbps, 2000) / 2) / 60;
        var work = shots.Sum(s => ShotSeconds(s.Engine, s.Seconds)) / 60 + 2;
        var estimate = offer.Offer.PerHour * (setup + work + Linger.TotalMinutes) / 60 + gb * offer.PerGb;
        return new(estimate, Math.Max(0.5, Math.Ceiling(estimate * 2 * 4) / 4), (int)Math.Ceiling(setup), (int)Math.Ceiling(work));
    }

    internal static double DownloadCost(VastOffer offer, string[] packs) => (ImageGb + Gb(packs)) * offer.PerGb;

    /// <summary>Only the guarded ComfyUI port is published. The models download before ComfyUI starts, so its first answer means ready; a failed download ends the machine.
    /// The last line is a timer on the machine itself: it ends its own rental after <paramref name="limit"/>, even when this PC is off.</summary>
    internal static object Machine(string token, string[] packs, TimeSpan limit, string label)
    {
        // Base64, as Vast passes these through a shell and splits lists at commas and semicolons.
        var timer = Convert.ToBase64String(Encoding.ASCII.GetBytes($"setsid nohup sh -c 'sleep {(long)limit.TotalSeconds}; vastai destroy instance $CONTAINER_ID --api-key $CONTAINER_API_KEY' >/dev/null 2>&1 </dev/null &\n"));
        return new
        {
            image = Image, disk = Disk(packs), label, runtype = "args",
            env = new Dictionary<string, string>
            {
                ["-p 8188:8188"] = "1", ["OPEN_BUTTON_TOKEN"] = token, ["WEB_PASSWORD"] = token, ["OPEN_BUTTON_PORT"] = "8188", ["ENABLE_AUTH"] = "true", ["ENABLE_HTTPS"] = "true",
                ["PORTAL_CONFIG"] = "localhost:8188:18188:/:ComfyUI", ["PROVISIONING_SCRIPT"] = "/bin/true", ["PROVISIONER_FAILURE_ACTION"] = "destroy",
                ["PROVISIONING_DOWNLOADS"] = string.Join(",", Downloads(packs).Select(f => f.Url + "|" + f.To)),
                ["PROVISIONING_POST_COMMANDS"] = $"echo {timer} | base64 -d | bash",
            },
        };
    }

    // ---------- graphs ----------

    private static object[] At(string node, int slot = 0) => [node, slot];
    private static object Node(string type, object inputs) => new { class_type = type, inputs };

    internal static Dictionary<string, object> Graph(string engine, VideoPrompts p, string? start) => engine == "vast|h3" ? H3(p, start) : Wan(p, start);

    // ComfyUI's own Wan 2.2 14B templates with their 4-step speed-up: the high-noise model does the first two steps, the low-noise one the rest. 16 frames a second.
    private static Dictionary<string, object> Wan(VideoPrompts p, string? start)
    {
        var (width, height) = p.LtxSize;
        var length = Math.Clamp(p.Seconds, 2, 5) * 16 + 1;
        var (kind, lora) = start is null ? ("t2v", "v1.1") : ("i2v", "v1");
        var graph = new Dictionary<string, object>
        {
            ["1"] = Node("UNETLoader", new { unet_name = $"wan2.2_{kind}_high_noise_14B_fp8_scaled.safetensors", weight_dtype = "default" }),
            ["2"] = Node("UNETLoader", new { unet_name = $"wan2.2_{kind}_low_noise_14B_fp8_scaled.safetensors", weight_dtype = "default" }),
            ["3"] = Node("LoraLoaderModelOnly", new { lora_name = $"wan2.2_{kind}_lightx2v_4steps_lora_{lora}_high_noise.safetensors", strength_model = 1.0, model = At("1") }),
            ["4"] = Node("LoraLoaderModelOnly", new { lora_name = $"wan2.2_{kind}_lightx2v_4steps_lora_{lora}_low_noise.safetensors", strength_model = 1.0, model = At("2") }),
            ["5"] = Node("ModelSamplingSD3", new { shift = 5.0, model = At("3") }),
            ["6"] = Node("ModelSamplingSD3", new { shift = 5.0, model = At("4") }),
            ["7"] = Node("CLIPLoader", new { clip_name = "umt5_xxl_fp8_e4m3fn_scaled.safetensors", type = "wan", device = "default" }),
            ["8"] = Node("VAELoader", new { vae_name = "wan_2.1_vae.safetensors" }),
            ["10"] = Node("CLIPTextEncode", new { text = p.Positive, clip = At("7") }),
            ["11"] = Node("CLIPTextEncode", new { text = p.Negative.Length > 0 ? p.Negative : "static, frozen, subtitles, text, watermark, overexposed, worst quality, low quality, deformed, extra fingers", clip = At("7") }),
            ["12"] = Node("EmptyHunyuanLatentVideo", new { width, height, length, batch_size = 1 }),
        };
        object[] yes = At("10"), no = At("11"), latent = At("12");
        if (start is not null)
        {
            graph["20"] = Node("LoadImage", new { image = start });
            graph["12"] = Node("WanImageToVideo", new { width, height, length, batch_size = 1, positive = At("10"), negative = At("11"), vae = At("8"), start_image = At("20") });
            (yes, no, latent) = (At("12"), At("12", 1), At("12", 2));
        }
        object Sampler(string model, string noise, long seed, int from, int to, string left, object[] input) => Node("KSamplerAdvanced", new { add_noise = noise, noise_seed = seed, steps = 4, cfg = 1.0, sampler_name = "euler", scheduler = "simple",
            start_at_step = from, end_at_step = to, return_with_leftover_noise = left, model = At(model), positive = yes, negative = no, latent_image = input });
        graph["13"] = Sampler("5", "enable", p.Seed, 0, 2, "enable", latent);
        graph["14"] = Sampler("6", "disable", 0, 2, 4, "disable", At("13"));
        graph["15"] = Node("VAEDecode", new { samples = At("14"), vae = At("8") });
        graph["16"] = Node("CreateVideo", new { fps = 16.0, images = At("15") });
        graph["9"] = Node("SaveVideo", new { video = At("16"), filename_prefix = "agentdeck/video", format = "auto", codec = "auto" });
        return graph;
    }

    /// <summary>H3 takes 17k + 5 frames at 24 a second.</summary>
    internal static int H3Frames(int seconds) => Math.Max(5, seconds * 24) is var n ? n + (5 - n % 17 + 17) % 17 : 0;

    // ComfyUI's own MiniMax H3 template with its 8-step speed-up. It films picture and sound together.
    private static Dictionary<string, object> H3(VideoPrompts p, string? start)
    {
        var (width, height) = p.LtxSize;
        var film = new Dictionary<string, object> { ["prompt"] = p.Positive, ["width"] = width, ["height"] = height, ["length"] = H3Frames(p.Seconds), ["clip"] = At("2"), ["vae"] = At("3") };
        var graph = new Dictionary<string, object>
        {
            ["1"] = Node("UNETLoader", new { unet_name = "minimax_h3_fl2va_pruned_int8_convrot.safetensors", weight_dtype = "default" }),
            ["2"] = Node("CLIPLoader", new { clip_name = "qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors", type = "minimax", device = "default" }),
            ["3"] = Node("VAELoader", new { vae_name = "minimax_h3_video_vae_int8_convrot.safetensors" }),
            ["4"] = Node("VAELoader", new { vae_name = "minimax_h3_audio_vae_fp32.safetensors" }),
            ["5"] = Node("LoraLoaderModelOnly", new { lora_name = "minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors", strength_model = 1.0, model = At("1") }),
            ["6"] = Node("MiniMaxH3ImageToVideo", film),
            ["7"] = Node("BasicGuider", new { model = At("5"), conditioning = At("6") }),
            ["8"] = Node("BasicScheduler", new { scheduler = "simple", steps = 8, denoise = 1.0, model = At("5") }),
            ["10"] = Node("KSamplerSelect", new { sampler_name = "res_multistep" }),
            ["11"] = Node("RandomNoise", new { noise_seed = p.Seed }),
            ["12"] = Node("SamplerCustomAdvanced", new { noise = At("11"), guider = At("7"), sampler = At("10"), sigmas = At("8"), latent_image = At("6", 1) }),
            ["13"] = Node("VAEDecode", new { samples = At("12"), vae = At("3") }),
            ["14"] = Node("VAEDecodeAudio", new { samples = At("12"), vae = At("4") }),
            ["15"] = Node("CreateVideo", new { fps = 24.0, images = At("13"), audio = At("14") }),
            ["9"] = Node("SaveVideo", new { video = At("15"), filename_prefix = "agentdeck/video", format = "auto", codec = "auto" }),
        };
        if (start is null) return graph;
        graph["20"] = Node("LoadImage", new { image = start });
        film["first_frame"] = At("20");
        return graph;
    }

    internal static string Dollars(double n) => "$" + n.ToString("0.00", CultureInfo.InvariantCulture);
}
