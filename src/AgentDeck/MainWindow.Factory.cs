using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AgentDeck;

// Content Factory: makes pictures and clips on this PC from a page the phone and the PC share (Phone\index.html, its #/factory tab).
// ContentFactory.cs has the queue; ComfyUI (ImageGeneration, VideoGeneration), LightEngine and, only when picked and confirmed, Higgsfield make the shots.
public partial class MainWindow
{
    private ContentFactory? factory;
    /// <summary>Tests put their own maker here before the factory is first used.</summary>
    internal FactoryMaker? FactoryMakerForTests;
    /// <summary>Tests stand in for Higgsfield's price here, so no key and no network is needed.</summary>
    internal Func<VideoPrompts, Task<decimal>>? FactoryPriceForTests;
    internal ContentFactory Factory
    {
        get
        {
            if (factory is not null) return factory;
            factory = new(store, Path.Combine(data, "factory"), FactoryMakerForTests ?? MakeShotAsync);
            var clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; // for shots set for tonight
            clock.Tick += (_, _) => { _ = factory.RunAsync(); _ = WatchFactoryRentalAsync(); };
            clock.Start();
            Closed += (_, _) => { clock.Stop(); factory.Close(); EndFactoryRentalNow(); };
            return factory;
        }
    }

    /// <summary>Picks up a list left unfinished when AgentDeck closed, and ends a rental nothing needs any more.</summary>
    private void ResumeFactory() { if (store.Load("factory-items", new List<FactoryItem>()).Any(i => i.State is "waiting" or "working") || FactoryRental is not null) _ = Factory.RunAsync(); }

    // ---------- making one shot ----------

    /// <summary>What ComfyUI on this PC had last time it ran, so its models can be picked before it is started.</summary>
    private sealed record FactoryModels(string[] Image, string[] Video);

    private static string[] VideoNames(bool wan, bool ltx) =>
        [.. wan ? new[] { "Wan 2.2" } : Array.Empty<string>(), .. ltx ? new[] { "LTX 2.5, with sound" } : Array.Empty<string>()];

    internal async Task<(string File, string Maker)> MakeShotAsync(FactoryItem item, FactoryCharacter? who, Action<string> say, CancellationToken ct)
    {
        if (item.Reel is { } reel) return await ReelEditor.MakeAsync(reel, item.Shape, Factory.Folder, say, ct);
        var words = FactoryWords(item, who);
        var picture = item.From ?? who?.Picture;
        var video = item.Kind == "video";
        var clip = new VideoPrompts(words, "", item.Seconds, item.Shape switch { "tall" => "9:16", "square" => "1:1", _ => "16:9" }, item.Seed);
        var still = new ImagePrompts(words, "", item.Shape switch { "tall" => "portrait", "wide" => "landscape", _ => "square" }, item.Seed);
        if (item.Paid)
        {
            if (settings.GoingDark) throw new InvalidOperationException("Going Dark is on, so nothing was sent to Kling.");
            if (Vault.Key(Higgsfield.KeyIdName) is not { } id || Vault.Key(Higgsfield.SecretName) is not { } secret) throw new InvalidOperationException(FactoryKeysMissing);
            return (await Higgsfield.GenerateAsync(id, secret, clip, Factory.Folder, say, ct), "Kling 4.5");
        }
        if (item.Rented) return await MakeOnVastAsync(item, still, clip, picture, say, ct);
        string? start = null;
        async Task Start(int width, int height) { if (picture is not null) start = await Task.Run(() => ContentFactory.Fit(picture, width, height, Factory.Folder), ct); }
        try
        {
            var comfy = item.Engine.StartsWith("comfy", StringComparison.Ordinal) || item.Engine == "auto" && (ComfyFolder is not null || await ComfyUi.UpAsync(ComfyUi.Local));
            if (comfy)
            {
                try { await ComfyUi.EnsureAsync(ComfyUi.Local, ComfyFolder, say, ct); }
                catch (InvalidOperationException) when (item.Engine == "auto" && LightEngine.Ready(item.Kind)) { comfy = false; } // ComfyUI will not start here, and there is another way
            }
            if (!comfy)
            {
                if (!LightEngine.Ready(item.Kind)) throw new InvalidOperationException($"Nothing on this PC can make a {(video ? "video" : "picture")} yet. Install ComfyUI and a model, then make it again.");
                var (w, h) = video ? LightEngine.VideoSize(clip.Aspect) : still.Size;
                await Start(w, h);
                return video ? await LightEngine.VideoAsync(clip, start, Factory.Folder, say, ct) : await LightEngine.ImageAsync(still, start, item.Closeness, Factory.Folder, say, ct);
            }
            var wanted = item.Engine.Split('|', 2) is [_, var named] ? named : null;
            var have = await ComfyUi.ModelsAsync(ComfyUi.Local, ct);
            var unets = await VideoGeneration.UnetsAsync(ComfyUi.Local, ct);
            var ltx = VideoGeneration.Ltx(unets, await VideoGeneration.ChoicesAsync(ComfyUi.Local, "CLIPLoader", "clip_name", ct), await VideoGeneration.ChoicesAsync(ComfyUi.Local, "VAELoader", "vae_name", ct));
            var wan = VideoGeneration.Pick(unets, words);
            var sound = ltx is { Unet: not null, Encoder: not null, VideoVae: not null, AudioVae: not null };
            store.Save("factory-comfy", new FactoryModels(ImageGeneration.ComfyNames(have), VideoNames(wan is not null, sound)));
            if (!video)
            {
                var style = ImageGeneration.ContentFamily(words);
                var file = (picture is not null && wanted is null ? ImageGeneration.ComfyFromPicture(style, have) : null)
                    ?? ImageGeneration.ComfyPick(wanted, style, have, (hardware ??= await Task.Run(DetectHardware, ct)).VramGb);
                // A model that cannot start from a picture still draws a character from their words. A start picture the person chose is never dropped quietly.
                if (item.From is null && ImageGeneration.ComfyFamily(file) is not ("sdxl" or "flux2-klein")) picture = null;
                await Start(still.Size.Width, still.Size.Height);
                say("Drawing with " + ImageGeneration.ComfyLabel(file));
                return (await ImageGeneration.ComfyAsync(ComfyUi.Local, file, still, Factory.Folder, ct, start: start, closeness: item.Closeness), ImageGeneration.ComfyLabel(file));
            }
            if (sound && picture is null && (wanted?.StartsWith("LTX", StringComparison.Ordinal) == true || wanted is null && (wan is null || VideoGeneration.PrefersLtx("auto", words))))
            {
                say("Filming with LTX 2.5");
                return (await VideoGeneration.ComfyAsync(ComfyUi.Local, VideoGeneration.LtxGraph(ltx.Unet!, ltx.Encoder!, ltx.VideoVae!, ltx.AudioVae!, clip), Factory.Folder, ct), "LTX 2.5");
            }
            if (wanted?.StartsWith("LTX", StringComparison.Ordinal) == true) throw new InvalidOperationException(sound ? "LTX 2.5 cannot start from a picture here. Pick Wan 2.2 for this one." : "LTX 2.5 is not complete in ComfyUI on this PC.");
            if (wan is null) throw new InvalidOperationException("ComfyUI on this PC has no video model yet. Add Wan2.2-TI2V-5B as a GGUF file, then make it again.");
            await Start(clip.Size.Width, clip.Size.Height);
            say("Filming with Wan 2.2");
            string? uploaded = null;
            if (start is not null)
            {
                using var client = new System.Net.Http.HttpClient(new System.Net.Http.SocketsHttpHandler { UseProxy = false }) { BaseAddress = ComfyUi.Local, Timeout = TimeSpan.FromSeconds(30) };
                uploaded = await ComfyUi.UploadAsync(client, start, ct);
            }
            return (await VideoGeneration.ComfyAsync(ComfyUi.Local, VideoGeneration.Graph(wan, clip, uploaded), Factory.Folder, ct), "Wan 2.2");
        }
        finally { if (start is not null) try { File.Delete(start); } catch (IOException) { } }
    }

    private const string FactoryKeysMissing = "Kling needs a Higgsfield API key. Add HF_API_KEY_ID and HF_API_KEY_SECRET on your PC, under Settings, Keys and logins.";
    private static string FactoryWords(FactoryItem item, FactoryCharacter? who) => FactoryDirection.Words(item.Prompt, who?.Look, item.Kind, item.Look, item.Camera, item.Light);

    /// <summary>Tests answer for the model that writes shots here.</summary>
    internal Func<string, Task<string>>? FactoryWriterForTests;

    /// <summary>Turns an idea into shots with the content-factory skill's rules. It only fills the page's box: nothing is made until the user sends it.</summary>
    private async Task<object> FactoryWriteAsync(string idea, string kind, int count, int seconds, FactoryCharacter? who, string? look, string? camera, string? light)
    {
        var local = settings.GoingDark || ModelCatalog.Explicit().IsMatch(idea + " " + who?.Look);
        var brief = FactoryDirection.Brief(FactoryDirection.Rules(SkillVault), idea, kind, count, seconds, who, look, camera, light);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        // A signed-in agent writes better shots than a small local model, so it goes first unless this has to stay on the PC. The next one steps in when one fails.
        var writers = new List<(string Name, Func<Task<string>> Ask)>();
        if (FactoryWriterForTests is { } test) writers.Add(("a stand-in", () => test(brief)));
        if (!local && roster.Claude && !settings.ClaudePaused && settings.ClaudeCreditsOff) writers.Add(("Claude", async () => (await ClaudeClient.RunAsync(Workspace, brief, _ => { }, limit.Token, useTools: false)).Text));
        if (!local && roster.Codex && !settings.CodexPaused) writers.Add(("Codex", async () =>
        {
            using var codex = new CodexClient(Workspace, useTools: false);
            await codex.InitializeAsync(limit.Token);
            return (await codex.RunAsync(brief, [], null, _ => { }, limit.Token)).Text;
        }));
        if (PromptWriter() is { } model) writers.Add((model.Name, async () => (await OllamaClient.ChatAsync(model, [new { role = "user", content = brief }], [], limit.Token)).Message.Str("content") ?? ""));
        if (writers.Count == 0) return new { status = "Writing needs Claude or Codex signed in, or a chat model in Ollama on this PC." };
        var why = "";
        foreach (var (name, ask) in writers)
            try
            {
                var shots = FactoryDirection.Shots(TextSafety.Clean(await ask()), count);
                if (shots.Length > 0) return new { status = "", shots, by = name };
                why = name + " did not send usable shots.";
            }
            catch (Exception ex) when (!limit.IsCancellationRequested) { why = name + " could not write them: " + ShortError(ex).TrimEnd('.') + "."; }
            catch (Exception) { return new { status = "Writing took longer than 4 minutes, so it was stopped. Try again, or write them yourself." }; }
        return new { status = why + " Try again, or write them yourself." };
    }

    private DateTimeOffset comfyLooked;
    private bool comfyUp;

    /// <summary>Lists ComfyUI's picture and video models for the page without starting it: from ComfyUI when it is running, else from its own models folder.</summary>
    internal async Task LookAtComfyAsync(Uri url, string? folder)
    {
        try
        {
            var had = store.Load("factory-comfy", new FactoryModels([], []));
            ComfyModels? have = null;
            comfyUp = await ComfyUi.UpAsync(url);
            if (comfyUp) have = await ComfyUi.ModelsAsync(url, CancellationToken.None);
            else if (had.Image.Length == 0 && folder is not null) have = await Task.Run(() => ComfyUi.OnDisk(folder));
            if (have is not null && ImageGeneration.ComfyNames(have) is { Length: > 0 } names && !names.SequenceEqual(had.Image)) store.Save("factory-comfy", had with { Image = names });
            if (comfyUp)
            {
                var unets = await VideoGeneration.UnetsAsync(url, CancellationToken.None);
                var encoders = await VideoGeneration.ChoicesAsync(url, "CLIPLoader", "clip_name", CancellationToken.None);
                var vaes = await VideoGeneration.ChoicesAsync(url, "VAELoader", "vae_name", CancellationToken.None);
                var wan = VideoGeneration.Pick(unets, "") is not null && encoders.Contains("umt5_xxl_fp8_e4m3fn_scaled.safetensors") && vaes.Contains("Wan2.2_VAE.safetensors");
                var ltx = VideoGeneration.Ltx(unets, encoders, vaes);
                var video = VideoNames(wan, ltx is { Unet: not null, Encoder: not null, VideoVae: not null, AudioVae: not null });
                var current = store.Load("factory-comfy", had);
                if (!video.SequenceEqual(current.Video)) store.Save("factory-comfy", current with { Video = video });
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or JsonException or IOException or UnauthorizedAccessException) { } // the page keeps the names it had
    }

    // ---------- the page ----------

    internal string FactoryPage(bool onPc = false)
    {
        var comfy = ComfyFolder is not null || comfyUp;
        bool lightImage = LightEngine.Ready("image"), lightVideo = LightEngine.Ready("video");
        if (DateTimeOffset.Now - comfyLooked > TimeSpan.FromSeconds(30)) { comfyLooked = DateTimeOffset.Now; _ = LookAtComfyAsync(ComfyUi.Local, ComfyFolder); }
        var had = store.Load("factory-comfy", new FactoryModels([], []));
        var engines = new List<object>();
        void Engine(string id, string name, string[] kinds, string note = "", bool paid = false, string? off = null, int least = 2, int most = 10) { if (kinds.Length > 0) engines.Add(new { id, name, kinds, note, paid, off, least, most }); }
        string[] both = ["image", "video"];
        string[] light = [.. lightImage ? ["image"] : Array.Empty<string>(), .. lightVideo ? ["video"] : Array.Empty<string>()];
        Engine("auto", "Automatic, free on this PC", comfy ? both : light, "Uses the best model this PC has.");
        if (comfy)
        {
            foreach (var m in had.Image) Engine("comfy|" + m, m, ["image"], "Free, in ComfyUI on this PC.");
            foreach (var m in had.Video) Engine("comfy|" + m, m, ["video"], "Free, in ComfyUI on this PC.");
            string[] unknown = [.. had.Image.Length == 0 ? ["image"] : Array.Empty<string>(), .. had.Video.Length == 0 ? ["video"] : Array.Empty<string>()];
            Engine("comfy", "ComfyUI", unknown, "Free. Its models show here once ComfyUI has run.");
        }
        Engine("light", "Light engine", light, "Free, for small graphics cards. Clips are slow and rough, so use it for tests.");
        foreach (var e in VastStudio.Engines)
            Engine(e.Id, e.Name + ", rented", [e.Kind], e.Id switch { "vast|klein" => "Rents an RTX 5090. Keeps a character's face well, at about 10 seconds a picture.", "vast|h3" => "Rents an RTX 5090. The best clips here, with sound, 5 to 10 seconds.", _ => "Rents an RTX 5090. Sharp motion, clips up to 5 seconds, no sound." } + " You see the most it can cost first.", true, VastOff, e.Id == "vast|h3" ? 5 : 2, e.Id == "vast|wan" ? 5 : 10);
        Engine("kling", "Kling 4.5, paid", ["video"], "Paid by the second through Higgsfield. You see the price before anything is sent.", true,
            settings.GoingDark ? "Going Dark is on, so paid cloud models are off." : Higgsfield.Ready ? null : FactoryKeysMissing);
        static object Choice(Direction d) => new { id = d.Id, name = d.Name, note = d.Note, tones = d.Tones };
        return PhoneData(new
        {
            machine = Environment.MachineName, onPc, paused = Factory.Paused, step = Factory.Step, reels = ReelEditor.Ready ? null : ReelEditor.Missing, captions = ReelCaptions.Styles.Select(c => new { id = c.Id, name = c.Name, hype = c.Hype }), engines, rental = FactoryRentalFacts(),
            looks = FactoryDirection.Looks.Select(Choice), frames = FactoryDirection.Frames.Select(Choice), moves = FactoryDirection.Moves.Select(Choice), lights = FactoryDirection.Lights.Select(Choice),
            characters = Factory.Characters.Select(c => new { id = c.Id, name = c.Name, look = c.Look, picture = c.Picture is null ? null : Path.GetFileNameWithoutExtension(c.Picture) }),
            items = Factory.Items.Reverse().Take(400).Select(i => new
            {
                id = i.Id, kind = i.Kind, prompt = i.Prompt, shape = i.Shape, seconds = i.Seconds, engine = i.Engine, state = i.State, note = i.Note, keep = i.Keep, took = i.Took, maker = i.Maker, cost = i.Cost, seed = i.Seed,
                at = i.At, after = i.After > DateTimeOffset.Now ? i.After : null, started = i.Started, character = i.Character, closeness = i.Closeness, look = i.Look, camera = i.Camera, light = i.Light, from = i.From is not null, file = i.File is not null,
                reel = i.Reel is not { } r ? null : new { clips = r.Clips.Select(Path.GetFileNameWithoutExtension), captions = r.Captions, pace = r.Pace, frame = r.Frame, title = r.Title, drop = r.Drop ?? [], fix = r.Fix ?? [] },
            }),
        });
    }

    /// <summary>One change from the page. status is "" when it was made, or why it was not. warning asks for a yes first, with the price.</summary>
    internal async Task<object> FactoryActionAsync(JsonElement body)
    {
        static object Said(string status) => new { status };
        string? Text(string key) => body.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : null;
        double Number(string key, double usual) => body.TryGetProperty(key, out var v) && v.TryGetDouble(out var n) ? n : usual;
        string? Upload() => PhoneUploads(body) is [{ IsImage: true } picture, ..] ? picture.Path : null;
        try
        {
            var item = Factory.Find(Text("id"));
            switch (Text("action"))
            {
                case "add":
                {
                    var prompts = body.TryGetProperty("prompts", out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(p => p.GetString()?.Trim() ?? "").Where(p => p.Length > 0).ToArray() : [];
                    var count = (int)Math.Clamp(Number("count", 1), 1, 4);
                    if (prompts.Length == 0) return Said("Say what it should show first.");
                    if (prompts.Length * count > ContentFactory.MaxShots) return Said($"That is more than {ContentFactory.MaxShots} at once. Send it in parts.");
                    if (prompts.Any(p => p.Length > 4000)) return Said("Keep each one under 4,000 characters.");
                    var kind = Text("kind") == "video" ? "video" : "image";
                    var engine = Text("engine") ?? "auto";
                    if (engine is not ("auto" or "light" or "comfy" or "kling") && !engine.StartsWith("comfy|", StringComparison.Ordinal) && !VastStudio.Makes(engine, kind) || engine == "kling" && kind != "video") return Said("Pick another model for this.");
                    var who = Factory.Who(Text("character"));
                    var from = Upload() ?? (Factory.Find(Text("from")) is { Kind: "image", File: { } made } ? made : null);
                    DateTimeOffset? after = Text("when") == "tonight" ? Tonight(DateTimeOffset.Now) : null;
                    var added = prompts.SelectMany(p => Enumerable.Range(0, count).Select(_ => new FactoryItem(Guid.NewGuid().ToString("N"), kind, p, Text("shape") is "wide" or "square" ? Text("shape")! : "tall",
                        (int)Math.Clamp(Number("seconds", 5), 2, 10), engine, DateTimeOffset.Now, Character: who?.Id, From: from, Closeness: Math.Clamp(Number("closeness", 0.6), 0.2, 0.9), After: after,
                        Look: FactoryDirection.Known(FactoryDirection.Looks, Text("look")), Camera: FactoryDirection.Known(FactoryDirection.Cameras(kind), Text("camera")), Light: FactoryDirection.Known(FactoryDirection.Lights, Text("light"))))).ToArray();
                    return await FactoryAddAsync(added, body);
                }
                case "reel":
                {
                    if (!ReelEditor.Ready) return Said(ReelEditor.Missing);
                    var clips = body.TryGetProperty("clips", out var ids) && ids.ValueKind == JsonValueKind.Array ? ids.EnumerateArray().Select(c => Factory.Clip(c.GetString())).ToArray() : [];
                    if (clips.Length == 0) return Said("Add your footage first.");
                    if (clips.Length > 12) return Said("Use up to 12 clips in one reel.");
                    if (clips.Contains(null)) return Said("Some of that footage is gone. Add it again.");
                    var title = Text("title") ?? "";
                    if (title.Length > 80) return Said("Keep the title under 80 characters.");
                    var drop = body.TryGetProperty("drop", out var left) && left.ValueKind == JsonValueKind.Array ? left.EnumerateArray().Select(n => n.GetInt32()).ToArray() : [];
                    var fix = body.TryGetProperty("fix", out var typed) && typed.ValueKind == JsonValueKind.Object ? typed.EnumerateObject().Where(f => int.TryParse(f.Name, out _)).ToDictionary(f => int.Parse(f.Name, CultureInfo.InvariantCulture), f => f.Value.GetString() ?? "") : [];
                    if (fix.Values.Any(f => f.Length > 600)) return Said("Keep each line under 600 characters.");
                    string One(string key, params string[] of) => of.Contains(Text(key)) ? Text(key)! : of[0];
                    var reel = new FactoryReel(clips!, One("captions", [.. ReelCaptions.Styles.Select(c => c.Id), "none"]), One("pace", "natural", "tight", "whole"), One("frame", "fill", "whole"), title, drop, fix);
                    return await FactoryAddAsync([new FactoryItem(Guid.NewGuid().ToString("N"), "video", title.Length > 0 ? title : clips.Length == 1 ? "Reel from 1 clip" : $"Reel from {clips.Length} clips", One("shape", "tall", "wide", "square"), 0, "reel", DateTimeOffset.Now, Reel: reel)], body);
                }
                case "write":
                {
                    if (Text("idea") is not { Length: > 0 and <= 8000 } idea) return Said("Type your idea first, up to 8,000 characters.");
                    var kind = Text("kind") == "video" ? "video" : "image";
                    return await FactoryWriteAsync(idea, kind, (int)Math.Clamp(Number("count", 1), 1, 20), (int)Math.Clamp(Number("seconds", 5), 2, 10), Factory.Who(Text("character")), Text("look"), Text("camera"), Text("light"));
                }
                case "again" when item is not null:
                    return await FactoryAddAsync([item with { Id = Guid.NewGuid().ToString("N"), At = DateTimeOffset.Now, State = "waiting", Note = null, File = null, Keep = false, Seed = 0, After = null, Started = null, Took = 0, Maker = null, Cost = null }], body);
                case "release":
                    foreach (var i in Factory.Items.Where(i => i.Rented && i.State is "waiting" or "working").ToArray()) Factory.Stop(i.Id);
                    return Said(await EndFactoryRentalAsync() ? "" : "Vast.ai did not confirm. Check your rentals on the Vast.ai website.");
                case "stop" when item is not null: Factory.Stop(item.Id); return Said("");
                case "keep" when item is not null: Factory.Keep(item.Id); return Said("");
                case "remove" when item is not null: Factory.Remove(item.Id); return Said("");
                case "pause": Factory.Pause(true); return Said("");
                case "resume": Factory.Pause(false); return Said("");
                case "clear": foreach (var i in Factory.Items.Where(i => i.State == "waiting").ToArray()) Factory.Stop(i.Id); return Said("");
                case "character":
                {
                    var saved = Factory.Who(Text("id"));
                    var picture = Upload() ?? (Factory.Find(Text("from")) is { Kind: "image", File: { } made } ? made : null);
                    if (Text("name") is not { Length: > 0 and <= 60 } name) return Said("Give this character a name, up to 60 characters.");
                    var look = Text("look") ?? "";
                    if (look.Length > 1500) return Said("Keep the description under 1,500 characters.");
                    if (look.Length == 0 && picture is null && saved?.Picture is null) return Said("Add a description or a picture.");
                    Factory.SaveCharacter(new(saved?.Id ?? Guid.NewGuid().ToString("N"), name, look, saved?.Picture), picture);
                    return Said("");
                }
                case "forget": Factory.RemoveCharacter(Text("id") ?? ""); return Said("");
                case "edit":
                {
                    var files = body.TryGetProperty("ids", out var shots) && shots.ValueKind == JsonValueKind.Array ? shots.EnumerateArray().Select(i => Factory.Find(i.GetString())?.File).OfType<string>().ToArray() : [];
                    if (files.Length == 0) return Said("Keep at least one finished shot first.");
                    if (Text("ask") is not { Length: > 0 } ask) return Said("Say what the finished video should be.");
                    var raw = Factory.Items.Where(i => i.File is not null && files.Contains(i.File)).SelectMany(i => i.Reel?.Clips ?? []).Distinct().ToArray();
                    var (id, status) = await PhoneSendAsync("+", $"Use the content-factory skill. {ask}\n\nUse these shots, in this order:\n" + string.Join("\n", files) + (raw.Length > 0 ? "\n\nThe raw footage behind them:\n" + string.Join("\n", raw) : ""));
                    return new { status, chat = id };
                }
                default: return Said("That one is no longer in the gallery.");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException or TaskCanceledException) { return Said(ShortError(ex)); }
    }

    /// <summary>Puts shots in the line. Paid ones go only after a yes to the price Higgsfield gives right now.</summary>
    private async Task<object> FactoryAddAsync(FactoryItem[] added, JsonElement body)
    {
        foreach (var item in added)
        {
            var words = FactoryWords(item, Factory.Who(item.Character));
            if (ModelCatalog.Explicit().IsMatch(words) && (item.Paid || ModelCatalog.Minor().IsMatch(words)))
                return new { status = item.Paid ? "Kling does not take explicit prompts. Nothing was sent." : "AgentDeck does not make sexual content involving minors." };
        }
        if (added.Any(i => i.Rented))
        {
            var (ask, agreedTo) = await AgreeVastAsync(added, body);
            if (ask is not null) return ask;
            added = agreedTo;
        }
        if (added.Any(i => i.Paid))
        {
            if (settings.GoingDark) return new { status = "Going Dark is on, so nothing was sent to Kling." };
            string? id = Vault.Key(Higgsfield.KeyIdName), secret = Vault.Key(Higgsfield.SecretName);
            if (FactoryPriceForTests is null && (id is null || secret is null)) return new { status = FactoryKeysMissing };
            if (added.Any(i => i.From is not null || Factory.Who(i.Character)?.Picture is not null)) return new { status = "Kling works from words only here. Take the start picture off, or pick a free model." };
            var clip = new VideoPrompts(FactoryWords(added[0], Factory.Who(added[0].Character)), Seconds: added[0].Seconds, Aspect: added[0].Shape switch { "tall" => "9:16", "square" => "1:1", _ => "16:9" });
            var each = FactoryPriceForTests is { } price0 ? await price0(clip) : await Higgsfield.EstimateAsync(id!, secret!, clip, default);
            var price = "$" + (each * added.Length).ToString("0.00", CultureInfo.InvariantCulture);
            if (!body.TryGetProperty("price", out var agreed) || agreed.GetString() != price)
                return new { status = "", price, warning = $"This sends {(added.Length == 1 ? "1 clip" : added.Length + " clips")} to Kling 4.5 through Higgsfield and costs about {price}." };
            added = [.. added.Select(i => i with { Cost = "$" + each.ToString("0.00", CultureInfo.InvariantCulture) })];
        }
        Factory.Add(added);
        return new { status = "", added = added.Length, id = added[0].Id };
    }

    /// <summary>11 PM today, or now when it is already night.</summary>
    internal static DateTimeOffset? Tonight(DateTimeOffset now) => now.Hour is >= 23 or < 5 ? null : new DateTimeOffset(now.Date.AddHours(23));

    // ---------- pictures and clips ----------

    /// <summary>A shot by its id, or a character's picture by its file name.</summary>
    private (string Path, string Type) FactoryFile(string? id, string? who, string? clip)
    {
        if (clip is not null) return (Factory.Clip(clip) is { } footage && File.Exists(footage + ".jpg") ? footage + ".jpg" : throw new InvalidOperationException("Not available."), "image/jpeg");
        var path = id is not null ? Factory.Find(id)?.File : Factory.Characters.FirstOrDefault(c => c.Picture is not null && Path.GetFileNameWithoutExtension(c.Picture) == who)?.Picture;
        if (path is null || !File.Exists(path)) throw new InvalidOperationException("Not available.");
        if (Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) return (path, "video/mp4");
        return (path, PhoneImage(path) ?? throw new InvalidOperationException("Not available."));
    }

    /// <summary>The bytes a player asked for ("bytes=0-1"). iPhones will not play a video from a server that cannot answer that. Null when it asked for all of it.</summary>
    internal static (long From, long To)? Range(string? header, long length)
    {
        if (Regex.Match(header ?? "", @"^bytes=(\d*)-(\d*)$") is not { Success: true } m || m.Groups[1].Length + m.Groups[2].Length is 0 or > 30) return null;
        var first = m.Groups[1].Length > 0 ? long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : Math.Max(0, length - long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        var last = m.Groups[1].Length > 0 && m.Groups[2].Length > 0 ? Math.Min(length - 1, long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : length - 1;
        return first <= last ? (first, last) : null;
    }

    private (byte[] Body, string Type, int Status, Dictionary<string, string> Headers) FactoryFileReply(System.Collections.Specialized.NameValueCollection query, string? range)
    {
        // Examples that ship with the app: a look drawn once by a free model, and a caption style drawn by the reel maker itself (--captions in the smoke project).
        var example = query["look"] is { } look && FactoryDirection.Known(FactoryDirection.Looks, look) is { } known ? $"looks/{known}.jpg" : query["caption"] is { } caption && ReelCaptions.Find(caption) is { } style ? $"captions/{style.Id}.png" : null;
        if (example is not null)
        {
            using var picture = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/AgentDeck;component/Phone/" + example)).Stream;
            using var whole = new MemoryStream();
            picture.CopyTo(whole);
            return (whole.ToArray(), example.EndsWith("png", StringComparison.Ordinal) ? "image/png" : "image/jpeg", 200, new() { ["Cache-Control"] = "private, max-age=604800" });
        }
        var (path, type) = Dispatcher.Invoke(() => FactoryFile(query["id"], query["who"], query["clip"]));
        if (query["small"] == "1" && type.StartsWith("image/", StringComparison.Ordinal)) (path, type) = (ContentFactory.Small(path), "image/jpeg"); // the grid's light copy
        var headers = new Dictionary<string, string> { ["Accept-Ranges"] = "bytes", ["Cache-Control"] = "private, max-age=604800" };
        if (query["save"] == "1") headers["Content-Disposition"] = $"attachment; filename=\"content-factory-{string.Concat(Path.GetFileNameWithoutExtension(path).Take(8))}{Path.GetExtension(path)}\"";
        using var file = File.OpenRead(path);
        var part = Range(range, file.Length);
        if (part is { } p) headers["Content-Range"] = $"bytes {p.From}-{p.To}/{file.Length}";
        var (from, to) = part ?? (0, file.Length - 1);
        var bytes = new byte[to - from + 1];
        file.Position = from;
        file.ReadExactly(bytes);
        return (bytes, type, part is null ? 200 : 206, headers);
    }

    // ---------- footage ----------

    private const long FootageMax = 8L << 30;

    /// <summary>One part of a clip being added. Parts come in order, so a phone video of any size fits through the page's own limit. The last part answers with what the clip is.</summary>
    internal async Task<object> FootageAsync(System.Collections.Specialized.NameValueCollection query, Stream part)
    {
        static object Said(string status) => new { status };
        var folder = Dispatcher.Invoke(() => Factory.Folder);
        try
        {
            if (!ReelEditor.Ready) return Said(ReelEditor.Missing);
            var kind = Path.GetExtension(query["name"] ?? "").ToLowerInvariant();
            if (!ReelEditor.Kinds.Contains(kind)) return Said("Add a video, like an MP4 or MOV.");
            if (!long.TryParse(query["size"], out var size) || !long.TryParse(query["at"], out var at) || size <= 0 || at < 0 || at >= size) return Said("That video is empty.");
            if (size > FootageMax) return Said("Keep each clip under 8 GB.");
            Directory.CreateDirectory(folder);
            var id = at == 0 ? "clip-" + Guid.NewGuid().ToString("N") : query["id"] ?? "";
            if (!Regex.IsMatch(id, "^clip-[0-9a-f]{32}$")) return Said("That video did not arrive whole. Add it again.");
            var file = Path.Combine(folder, id + kind);
            var coming = file + ".part";
            if (at == 0 && new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace < size + (2L << 30)) return Said("There is not enough free space on this PC's drive for that clip.");
            await using (var to = new FileStream(coming, at == 0 ? FileMode.CreateNew : FileMode.Open, FileAccess.Write))
            {
                if (to.Length != at) return Said("That video did not arrive whole. Add it again.");
                to.Position = at;
                await part.CopyToAsync(to);
                if (to.Length < size) return new { status = "", id };
            }
            var facts = await ReelEditor.ProbeAsync(coming, default);
            File.Move(coming, file);
            await ReelEditor.PosterAsync(file, facts, default);
            return new { status = "", id, seconds = facts.Seconds, width = facts.Width, height = facts.Height };
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return Said(ShortError(ex)); }
    }

    /// <summary>What is said in a reel's footage, line by line. Null until the PC has listened to it.</summary>
    private string FactoryLines(string? id)
    {
        var reel = Factory.Find(id)?.Reel ?? throw new InvalidOperationException("Not available.");
        var clips = reel.Clips.Select(ReelEditor.Heard).ToArray();
        return JsonSerializer.Serialize(new { lines = clips.Contains(null) ? null : clips.SelectMany(c => ReelEditor.Lines(c!.Words)).Select(l => string.Join(' ', l.Select(w => w.Text))) });
    }

    private (byte[] Body, string Type) FactoryFileForPhone(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (bytes, type, status, headers) = FactoryFileReply(request.QueryString, request.Headers["Range"]);
        response.StatusCode = status;
        foreach (var (name, value) in headers) response.Headers[name] = value;
        return (bytes, type);
    }

    // ---------- on the PC ----------

    private const string FactoryHost = "https://agentdeck.factory/";
    private Window? factoryWindow;

    private void ShowFactory(object sender, RoutedEventArgs e) => _ = OpenFactoryAsync();

    /// <summary>The same page in its own window. Its requests are answered here, inside AgentDeck: no port is opened and phone access can be off.</summary>
    internal async Task<WebView2?> OpenFactoryAsync()
    {
        if (factoryWindow is not null) { factoryWindow.Activate(); return factoryWindow.Content as WebView2; }
        var canvas = (System.Windows.Media.SolidColorBrush)Appearance.Brush("Canvas");
        var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, canvas.Color.R, canvas.Color.G, canvas.Color.B) };
        var window = factoryWindow = new Window { Owner = LiveOwner(this), Title = "Content Factory", Width = 1180, Height = 820, MinWidth = 420, MinHeight = 520, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = canvas, Icon = Icon, Content = web };
        window.Closed += (_, _) => { factoryWindow = null; web.Dispose(); };
        window.Show();
        try
        {
            var environment = await (previewEnvironment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(data, "preview")));
            await web.EnsureCoreWebView2Async(environment);
            var core = web.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false; core.Settings.AreDevToolsEnabled = false; core.Settings.IsStatusBarEnabled = false;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith(FactoryHost, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
            core.AddWebResourceRequestedFilter(FactoryHost + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += async (_, e) =>
            {
                using var wait = e.GetDeferral();
                var headers = new Dictionary<string, string> { ["Content-Security-Policy"] = PhonePolicy, ["X-Content-Type-Options"] = "nosniff", ["Cache-Control"] = "no-store" };
                byte[] body = []; var (type, status) = ("text/plain", 200);
                try
                {
                    var range = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
                    (body, type, status, var more) = await FactoryAnswerAsync(e.Request.Method, new Uri(e.Request.Uri), e.Request.Content, range);
                    foreach (var (name, value) in more) headers[name] = value;
                }
                catch (Exception ex) when (ex is InvalidOperationException or JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { status = 400; }
                headers["Content-Type"] = type;
                if (factoryWindow == window) e.Response = environment.CreateWebResourceResponse(new MemoryStream(body), status, status < 400 ? "OK" : "Refused", string.Join("\r\n", headers.Select(h => h.Key + ": " + h.Value)));
            };
            core.Navigate(FactoryHost);
            return web;
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            if (factoryWindow == window) window.Content = new TextBlock { Text = "Content Factory needs the WebView2 runtime: " + ex.Message, Foreground = Appearance.Brush("Text"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24) };
            return null;
        }
    }

    private async Task<(byte[] Body, string Type, int Status, Dictionary<string, string> Headers)> FactoryAnswerAsync(string method, Uri uri, Stream? content, string? range)
    {
        const string json = "application/json";
        if (method == "GET")
            switch (uri.AbsolutePath)
            {
                case "/": return (Encoding.UTF8.GetBytes(PhonePage(ShownTheme).Replace("<html lang=\"en\">", "<html lang=\"en\" class=\"solo\">")), "text/html; charset=utf-8", 200, []);
                case "/factory": return (Encoding.UTF8.GetBytes(FactoryPage(onPc: true)), json, 200, []);
                case "/factory/file": var query = System.Web.HttpUtility.ParseQueryString(uri.Query); return await Task.Run(() => FactoryFileReply(query, range));
                case "/factory/lines": return (Encoding.UTF8.GetBytes(FactoryLines(System.Web.HttpUtility.ParseQueryString(uri.Query)["id"])), json, 200, []);
                case "/inter-400.ttf": return (PhoneFont("Regular"), "font/ttf", 200, []);
                case "/inter-600.ttf": return (PhoneFont("SemiBold"), "font/ttf", 200, []);
                case "/icon.png": return (PhoneIcon.Value, "image/png", 200, []);
            }
        if (method == "POST" && uri.AbsolutePath == "/factory/footage" && content is not null) return (JsonSerializer.SerializeToUtf8Bytes(await FootageAsync(System.Web.HttpUtility.ParseQueryString(uri.Query), content)), json, 200, []);
        if (method != "POST" || uri.AbsolutePath != "/factory" || content is null) throw new InvalidOperationException("Unknown page.");
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy);
        if (copy.Length > PhoneUploadMax) throw new InvalidOperationException("Too large.");
        using var body = JsonDocument.Parse(copy.ToArray());
        if (body.RootElement.TryGetProperty("action", out var action) && action.GetString() == "show") // only the PC has a folder to show
        {
            if (Factory.Find(body.RootElement.Str("id"))?.File is not { } file || !File.Exists(file)) return (Encoding.UTF8.GetBytes("""{"status":"That file is gone."}"""), json, 200, []);
            var explorer = new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = false, Arguments = $"/select,\"{file}\"" };
            System.Diagnostics.Process.Start(explorer)?.Dispose();
            return (Encoding.UTF8.GetBytes("""{"status":""}"""), json, 200, []);
        }
        return (JsonSerializer.SerializeToUtf8Bytes(await FactoryActionAsync(body.RootElement)), json, 200, []);
    }
}
