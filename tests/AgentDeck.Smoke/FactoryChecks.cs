using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgentDeck;

/// <summary>Content Factory: the line of shots, what survives a restart, that nothing paid goes without a yes, and the page on the phone and the PC.
/// Everything is made by a stand-in. --factory-live serves the page for a browser; AGENTDECK_FACTORY_REAL=1 lets it use this PC's own models.</summary>
internal static class FactoryChecks
{
    private const string Owner = "you@example.com";
    private static void Check(bool pass, string text) { if (!pass) throw new InvalidOperationException(text); Console.WriteLine("PASS: " + text); }
    private static async Task Until(Func<bool> done, string what) { for (var i = 0; i < 400; i++) { if (done()) return; await Task.Delay(25); } throw new InvalidOperationException("Never happened: " + what); }

    public static void Run(bool live = false) => TestWindow.Run(Path.Combine(Path.GetTempPath(), "AgentDeck-factory", Guid.NewGuid().ToString("N")), live ? LiveAsync : ChecksAsync, limit: live ? TimeSpan.FromMinutes(40) : null);

    /// <summary>--reel and a video: makes a real reel from it in three caption styles, in the temp folder's agentdeck-reel, and says what was kept.</summary>
    public static async Task ReelAsync(string video)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "agentdeck-reel")).FullName;
        var clip = Path.Combine(folder, "clip-" + Guid.NewGuid().ToString("N") + Path.GetExtension(video).ToLowerInvariant());
        File.Copy(video, clip);
        foreach (var (captions, pace, shape, frame) in new[] { ("focus", "natural", "tall", "fill"), ("punch", "tight", "tall", "whole"), ("form", "whole", "wide", "whole") })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (file, _) = await ReelEditor.MakeAsync(new([clip], captions, pace, frame, "Stop guessing your ARV"), shape, folder, _ => { }, default);
            var named = Path.Combine(folder, Path.GetFileNameWithoutExtension(video) + "-" + captions + ".mp4");
            File.Move(file, named, true);
            var heard = ReelEditor.Heard(clip)!;
            Console.WriteLine($"{named} in {watch.Elapsed.TotalSeconds:0} s, from {heard.Seconds:0.0} s, keeps {string.Join(" ", ReelEditor.Keep(heard, pace, new HashSet<int>()).Select(k => $"{k.Start:0.00}-{k.End:0.00}"))}");
            if (captions == "focus") Console.WriteLine(string.Join(" ", heard.Words.Select(w => $"{w.Text}@{w.Start:0.00}-{w.End:0.00}")));
        }
    }

    /// <summary>--captions: makes the example picture of every caption style with the reel's own drawing, into Phone/captions.</summary>
    public static async Task CaptionsAsync()
    {
        var work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "agentdeck-captions")).FullName;
        foreach (var style in ReelCaptions.Styles)
        {
            await File.WriteAllTextAsync(Path.Combine(work, "a.ass"), ReelEditor.Subtitles([new("Real", 0, 0.5), new("money", 0.5, 2)], [], style.Id, "tall", "", 2));
            var (code, said) = await LightEngine.StartAsync(ToolPath.Find("ffmpeg")!, ["-nostdin", "-y", "-v", "error", "-f", "lavfi", "-i", "color=black@0:s=1080x1920:d=2,format=rgba", "-vf", "ass=a.ass:alpha=1,crop=760:260:120:1260,lutrgb=r=(val-16)*255/219:g=(val-16)*255/219:b=(val-16)*255/219", "-ss", "1.5", "-frames:v", "1", Path.GetFullPath($"src/AgentDeck/Phone/captions/{style.Id}.png")], _ => { }, default, work);
            Check(code == 0, "Example of " + style.Id);
        }
    }

    private static string Picture(string folder, int width = 300, int height = 200)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (180, 140, (byte)(i / 4 % width * 255 / width), 255);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var to = File.Create(file);
        png.Save(to);
        return file;
    }

    private static FactoryItem Shot(string prompt, string engine = "auto", string state = "waiting") => new(Guid.NewGuid().ToString("N"), engine == "kling" ? "video" : "image", prompt, "tall", 5, engine, DateTimeOffset.Now, state);

    private sealed class FakeServer(Func<HttpRequestMessage, string> answer) : HttpMessageHandler
    {
        public string? Auth;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Auth = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request), Encoding.UTF8, "application/json") });
        }
    }

    private static async Task ChecksAsync(MainWindow window, DeckStore store)
    {
        var folder = Path.Combine(Path.GetTempPath(), "agentdeck-factory-" + Guid.NewGuid().ToString("N"));

        // ---------- pieces ----------
        Check(MainWindow.Range("bytes=0-1", 100) == (0, 1) && MainWindow.Range("bytes=90-", 100) == (90, 99) && MainWindow.Range("bytes=-10", 100) == (90, 99) && MainWindow.Range("bytes=50-500", 100) == (50, 99)
            && MainWindow.Range(null, 100) is null && MainWindow.Range("bytes=100-", 100) is null && MainWindow.Range("bytes=-", 100) is null && MainWindow.Range("bytes=0-1,5-6", 100) is null, "A video player gets the part of a clip it asks for");
        DateTimeOffset At(int hour) => new(new DateTime(2026, 3, 4, hour, 30, 0));
        Check(MainWindow.Tonight(At(14)) is { Hour: 23, Day: 4 } && MainWindow.Tonight(At(23)) is null && MainWindow.Tonight(At(2)) is null, "Tonight means 11 PM, or right away when it is already night");
        Check(LightEngine.Step("  |=====>    | 12/26 - 3.10s/it", 26) == 12 && LightEngine.Step("  |=====| 680/680 - 900it/s", 26) is null, "Progress counts drawing steps, not the model loading");
        Check(FactoryDirection.Words("walks home.", "Woman, 28,", "video", "clay", "push", "neon") is var said && said.StartsWith("Woman, 28, walks home, slow steady push in") && said.Contains("neon") && said.EndsWith("studio softbox light")
            && FactoryDirection.Words("a cat", null, "image", null, "push", "nope") == "a cat", "A look, camera and light become words, and a clip's camera move never lands in a picture");
        Check(FactoryDirection.Shots("<think>hm</think>Here are your shots:\n1. A wide valley at first light\n2) \"The fox stops and looks up\"\n- Close on the fox, breath in the cold\n", 2) is ["A wide valley at first light", "The fox stops and looks up"]
            && FactoryDirection.Shots("```\nA fox runs.\nSnow falls.\n```", 1) is ["A fox runs. Snow falls."] && FactoryDirection.Shots("  ", 1).Length == 0, "Written shots lose their numbers, quotes and remarks");
        var fitted = ContentFactory.Fit(Picture(folder), 832, 1216, folder);
        using (var read = File.OpenRead(fitted)) Check(BitmapFrame.Create(read, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) is { PixelWidth: 832, PixelHeight: 1216 }, "A start picture is cropped to the shot's exact size");
        string Graph(object graph) => JsonSerializer.Serialize(graph);
        var from = Graph(ImageGeneration.ComfyGraph("animagine-xl-4.0-opt.safetensors", new("a cat"), "start.png", 0.6));
        Check(from.Contains("LoadImage") && from.Contains("VAEEncode") && from.Contains("\"denoise\":0.6") && !from.Contains("EmptyLatentImage") && !Graph(ImageGeneration.ComfyGraph("animagine-xl-4.0-opt.safetensors", new("a cat"))).Contains("LoadImage"), "A picture can start from another picture in ComfyUI");
        Check(Graph(VideoGeneration.Graph("w.gguf", new("a cat"), "start.png")).Contains("start_image") && !Graph(VideoGeneration.Graph("w.gguf", new("a cat"))).Contains("start_image"), "A clip can start from a picture in ComfyUI");
        var priced = ""; var hf = new FakeServer(r => { priced = r.RequestUri!.AbsoluteUri; return "{\"usd\":\"0.985\"}"; });
        Check(await Higgsfield.EstimateAsync("id", "secret", new("a cat"), default, hf) == 0.985m && priced.StartsWith("https://api.higgsfield.ai/estimate/kling-video/") && hf.Auth == "Key id:secret", "The Kling price comes from Higgsfield's estimate, which makes nothing");

        // ---------- a reel from footage ----------
        // Two sentences with a second of quiet between them, then a door 2 s after the last word.
        var sound = Enumerable.Range(0, 800).Select(i => i is (>= 50 and < 200) or (>= 300 and < 420) or (>= 620 and < 640) ? -20f : -60f).ToArray();
        ReelWord[] spoken = [new("You", 0.5, 0.9), new("missed", 0.9, 1.4), new("it.", 1.4, 1.6), new("Gone", 3, 3.4), new("now.", 3.4, 3.8)];
        var take = new ReelClip(8, 1080, 1920, 30, null, true, spoken, sound);
        var none = new HashSet<int>();
        Check(ReelEditor.Keep(take, "natural", none) is [var one, var two] && one is { Start: < 0.4, End: > 2.1 and < 2.4 } && two is { Start: > 2.7 and < 2.95, End: > 4.3 and < 4.6 }, "Dead air goes, a word that rings on past its written end stays whole, and a door is not speech");
        Check(ReelEditor.Keep(take, "whole", none) is [(0, 8)] && ReelEditor.Keep(take with { Words = [] }, "tight", none) is [(0, 8)], "Keep all, and a clip nobody talks in, lose nothing");
        Check(ReelEditor.Lines(spoken).Count == 2 && ReelEditor.Keep(take, "natural", new HashSet<int> { 0 }) is [{ Start: > 2 }] && ReelEditor.Keep(take, "whole", new HashSet<int> { 0, 1 }).Count == 0, "Leaving out a line cuts it from the video");
        Check(ReelEditor.Retype(spoken[..3], "He missed it.") is [{ Text: "He", Start: 0.5 }, _, _] && ReelEditor.Retype(spoken[..3], "Compr") is [{ Text: "Compr", Start: 0.5, End: > 1.59 }], "A retyped caption keeps the time of what was said");
        var subs = ReelEditor.Subtitles(spoken, [2.5], "focus", "tall", "Stop {\\b1} guessing", 4.5);
        Check(subs.Contains("Stop (/b1) guessing") && subs.Split("Dialogue: 3,").Length == 10 && subs.Contains("Dialogue: 1,0:00:03.00,0:00:03.40,Draw") && subs.Contains("\\c&HFF5B2D&"), "Words join as they are said with a box on the newest one, and a title cannot carry commands");
        var far = ReelCaptions.Styles.Where(c => { var wide = ReelEditor.Subtitles([new("Extraordinarily", 0, 1), new("complicated{\\p0}", 1, 2), new("déjà", 2, 3), new("Привет", 3, 4)], [], c.Id, "tall", "", 4); return !wide.Contains("Dialogue: 3,") || wide.Contains("{\\p0}{") || wide.Split("\\pos(").Skip(1).Select(p => double.Parse(p[..p.IndexOf(',')], CultureInfo.InvariantCulture)).Any(at => at is < 60 or > 940); }).Select(c => c.Id).ToArray();
        Check(far.Length == 0 && ReelEditor.Subtitles(spoken, [], "none", "tall", "", 4) is var plain && !plain.Contains("Dialogue"), "Every caption style draws long and accented words inside the safe area" + string.Concat(far));
        Check(ReelEditor.Tidy([("[MUSIC", 0, 1), ("PLAYING]", 1, 2), ("Hi", 2, 9), (",", 2.1, 2.2), ("there", 2.5, 3)], 4) is [{ Text: "Hi,", End: 2.5 }, { Text: "there" }], "Described sounds are not captions, and words never overlap");

        // ---------- the line ----------
        var gates = new Dictionary<string, TaskCompletionSource>(); var making = 0; var most = 0; var sent = new List<string>();
        async Task<(string, string)> Make(FactoryItem item, FactoryCharacter? who, Action<string> say, CancellationToken ct)
        {
            if (item.Rented || item.Reel is not null) return await window.MakeShotAsync(item, who, say, ct);
            sent.Add(item.Prompt); most = Math.Max(most, ++making);
            try
            {
                say("Drawing, step 1 of 2");
                if (gates.TryGetValue(item.Prompt, out var gate)) await gate.Task.WaitAsync(ct);
                if (item.Prompt == "breaks") throw new IOException("The model file is damaged.");
                if (item.Kind == "image") return (Picture(Path.Combine(folder, "made")), "Stand-in");
                var clip = Path.Combine(folder, "made", Guid.NewGuid().ToString("N") + ".mp4");
                await File.WriteAllBytesAsync(clip, Enumerable.Range(0, 1000).Select(i => (byte)i).ToArray(), ct);
                return (clip, "Stand-in");
            }
            finally { making--; }
        }
        var line = new ContentFactory(store, Path.Combine(folder, "made"), Make);
        gates["one"] = new();
        line.Add([Shot("one"), Shot("breaks"), Shot("two")]);
        await Until(() => making == 1, "first shot starts");
        Check(line.Items[0].State == "working" && line.Items[1].State == "waiting" && line.Step == "Drawing, step 1 of 2", "Shots are made one at a time and say how far they are");
        gates["one"].SetResult();
        await Until(() => line.Items.All(i => i.State is "done" or "failed"), "line finishes");
        Check(most == 1 && line.Items[1] is { State: "failed", Note: "The model file is damaged." } && line.Items[2] is { State: "done", Seed: > 0, File: not null }, "One bad shot says why and the rest still get made");
        gates["long"] = new();
        line.Add([Shot("long"), Shot("after")]);
        await Until(() => making == 1, "long shot starts");
        line.Pause(true); line.Stop(line.Items[3].Id);
        await Until(() => line.Items[3].State == "stopped", "stop");
        await Task.Delay(100);
        Check(line.Items[4].State == "waiting" && !sent.Contains("after"), "Stop ends the render, and a paused line starts nothing");
        line.Pause(false);
        await Until(() => line.Items[4].State == "done", "resume");
        line.Add([Shot("later") with { After = DateTimeOffset.Now.AddHours(3) }]);
        await Task.Delay(100);
        Check(line.Items[5].State == "waiting", "A shot set for tonight waits for tonight");
        var file = line.Items[2].File!;
        line.Remove(line.Items[2].Id);
        var outside = Picture(Path.Combine(folder, "mine"));
        store.Save("factory-items", new List<FactoryItem> { Shot("free", state: "working"), Shot("paid", "kling", "working"), Shot("kept", state: "done") with { File = outside } });
        var again = new ContentFactory(store, Path.Combine(folder, "made"), Make);
        Check(!File.Exists(file) && again.Items[0].State == "waiting" && again.Items[1] is { State: "failed", Note: not null } && !sent.Contains("paid"), "After a restart a free shot starts over, and a paid one is never sent twice");
        again.Remove(again.Items[2].Id);
        Check(File.Exists(outside), "Delete never touches a file the factory did not make");
        store.Save("factory-items", new List<FactoryItem>());

        // ---------- the page ----------
        window.notify = new NotifySettings(Sounds: false, Flash: false);
        window.FactoryMakerForTests = Make;
        window.RemoteOwner = Owner;
        window.RemotePeerTrusted = (_, _) => true;
        window.StartRemote();
        try
        {
            using var http = new HttpClient();
            HttpRequestMessage Request(string path, object? body = null, string login = Owner, bool header = true)
            {
                var r = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, $"http://127.0.0.1:{MainWindow.RemotePort}{path}");
                r.Headers.Add("Tailscale-User-Login", login);
                if (body is not null) r.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                if (body is not null && header) r.Headers.Add("X-AgentDeck", "1");
                return r;
            }
            async Task<JsonElement> Page() { using var reply = await http.SendAsync(Request("/factory")); return JsonDocument.Parse(await reply.Content.ReadAsStringAsync()).RootElement.GetProperty("data"); }
            async Task<JsonElement> Do(object body) { using var reply = await http.SendAsync(Request("/factory", body)); return JsonDocument.Parse(await reply.Content.ReadAsStringAsync()).RootElement; }
            async Task<string> Status(object body) => (await Do(body)).GetProperty("status").GetString()!;
            object Add(string prompt, string kind = "image", string engine = "auto", string? character = null, string? start = null) => new { action = "add", kind, prompts = new[] { prompt }, shape = "wide", engine, character, from = start };

            using (var other = await http.SendAsync(Request("/factory", Add("x"), login: "guest@example.com"))) Check(other.StatusCode == HttpStatusCode.Forbidden, "Someone else on the tailnet cannot make anything");
            using (var site = await http.SendAsync(Request("/factory", Add("x"), header: false))) Check(site.StatusCode == HttpStatusCode.BadRequest && window.Factory.Items.Count == 0, "Another site's page cannot make anything");
            Check(await Status(Add("a red kayak")) == "" && await Status(Add("waves", "video")) == "", "The phone can order a picture and a clip");
            await Until(() => window.Factory.Items.Count == 2 && window.Factory.Items.All(i => i.State == "done"), "phone shots");
            var items = (await Page()).GetProperty("items").EnumerateArray().ToArray();
            string clipId = items[0].GetProperty("id").GetString()!, pictureId = items[1].GetProperty("id").GetString()!;
            Check(items[0].GetProperty("kind").GetString() == "video" && !(await Page()).GetRawText().Contains("agentdeck-factory-"), "The gallery is newest first and never shows a path on the PC");
            var part = Request("/factory/file?id=" + clipId); part.Headers.Range = new RangeHeaderValue(10, 19);
            using (var reply = await http.SendAsync(part))
                Check(reply.StatusCode == HttpStatusCode.PartialContent && reply.Content.Headers.ContentRange?.ToString() == "bytes 10-19/1000" && (await reply.Content.ReadAsByteArrayAsync()).SequenceEqual(Enumerable.Range(10, 10).Select(i => (byte)i)), "An iPhone can play a clip, which needs parts of the file");
            using (var reply = await http.SendAsync(Request("/factory/file?small=1&id=" + pictureId))) Check(reply.Content.Headers.ContentType?.MediaType == "image/jpeg", "The gallery loads light copies of pictures");
            using (var reply = await http.SendAsync(Request("/factory/file?id=../../window.db"))) Check(reply.StatusCode == HttpStatusCode.BadRequest, "Only shots in the gallery can be opened, never a path");

            Check(await Status(Add("naked 12 year old girl")) != "" && window.Factory.Items.Count == 2, "Sexual content with minors is refused");
            Check(await Status(Add("a cat", "video", "kling", start: pictureId)) != "" && window.Factory.Items.Count == 2, "Kling is refused without a key, or with a picture it cannot use, and nothing is sent");
            window.FactoryPriceForTests = _ => Task.FromResult(0.985m);
            object Paid(string? price) => new { action = "add", kind = "video", prompts = new[] { "waves", "sand" }, engine = "kling", price };
            var asked = await Do(Paid(null));
            Check(asked.GetProperty("price").GetString() == "$1.97" && asked.GetProperty("warning").GetString()!.Contains("2 clips") && window.Factory.Items.Count == 2, "A paid list shows its whole price first and sends nothing");
            Check((await Do(Paid("$0.10"))).TryGetProperty("warning", out _) && window.Factory.Items.Count == 2, "A yes to another price is not a yes");
            Check((await Do(Paid("$1.97"))).TryGetProperty("added", out _) && window.Factory.Items.Count == 4 && window.Factory.Items[^1].Cost == "$0.99", "A yes to the price shown sends the list");
            await Until(() => window.Factory.Items.All(i => i.State == "done"), "paid stand-ins");
            Check((await Do(new { action = "again", id = window.Factory.Items[^1].Id })).TryGetProperty("warning", out _) && window.Factory.Items.Count == 4, "Making a paid clip again asks again");
            Check(await Status(new { action = "character", name = "Maya", look = "" }) != "" && await Status(new { action = "character", name = "Maya", look = "short curly black hair.", from = pictureId }) == "", "A character needs a look or a picture");
            var maya = (await Page()).GetProperty("characters")[0];
            await Status(new { action = "remove", id = pictureId });
            using (var reply = await http.SendAsync(Request("/factory/file?who=" + maya.GetProperty("picture").GetString()))) Check(reply.IsSuccessStatusCode, "A character keeps its picture when the shot it came from is deleted");
            Check(await Status(Add("waving", character: maya.GetProperty("id").GetString())) == "" && window.Factory.Items[^1].Character == window.Factory.Characters[0].Id, "A saved character goes into a new shot");
            Check(await Status(new { action = "add", kind = "image", prompts = Enumerable.Repeat("x", ContentFactory.MaxShots + 1) }) != "", "A list too long is refused with the reason");
            Check(await Status(new { action = "edit", ids = Array.Empty<string>(), ask = "cut it" }) != "", "Editing needs a finished shot");

            // ---------- footage ----------
            if (ReelEditor.Ready)
            {
                var clipFile = Path.Combine(folder, "take.mp4");
                var (made, _) = await LightEngine.StartAsync(ToolPath.Find("ffmpeg")!, ["-y", "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=640x360:r=30:d=2", "-c:v", "libx264", "-pix_fmt", "yuv420p", clipFile], _ => { }, default);
                var whole = await File.ReadAllBytesAsync(clipFile);
                async Task<JsonElement> Send(string name, byte[] part, long at, string id = "", string login = Owner)
                {
                    var r = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{MainWindow.RemotePort}/factory/footage?name={name}&size={whole.Length}&at={at}&id={id}") { Content = new ByteArrayContent(part) };
                    r.Headers.Add("Tailscale-User-Login", login); r.Headers.Add("X-AgentDeck", "1");
                    using var reply = await http.SendAsync(r);
                    return reply.IsSuccessStatusCode ? JsonDocument.Parse(await reply.Content.ReadAsStringAsync()).RootElement : default;
                }
                var half = whole.Length / 2;
                var begun = (await Send("take.mp4", whole[..half], 0)).GetProperty("id").GetString()!;
                Check((await Send("take.mp4", whole[half..], half + 1, begun)).GetProperty("status").GetString() != "" && (await Send("take.mp4", whole[half..], half, "../../window")).GetProperty("status").GetString() != "" && (await Send("take.exe", whole, 0)).GetProperty("status").GetString() != "" && (await Send("take.mp4", whole, 0, login: "guest@example.com")).ValueKind == JsonValueKind.Undefined, "A part out of place, a path, a file that is not a video and a stranger are all refused");
                var whole1 = await Send("take.mp4", whole[half..], half, begun);
                Check(made == 0 && whole1.GetProperty("width").GetInt32() == 640 && Math.Abs(whole1.GetProperty("seconds").GetDouble() - 2) < 0.1, "Footage arrives in parts and is read");
                using (var reply = await http.SendAsync(Request("/factory/file?clip=" + begun))) Check(reply.Content.Headers.ContentType?.MediaType == "image/jpeg", "The page can show the footage's first frame");
                Check(await Status(new { action = "reel", clips = Array.Empty<string>() }) != "" && await Status(new { action = "reel", clips = new[] { "clip-" + new string('0', 32) } }) != "", "A reel needs footage that is here");
                Check(await Status(new { action = "reel", clips = new[] { begun, begun }, captions = "punch", shape = "square", frame = "whole", title = "Two takes" }) == "", "The page can order a reel");
                await Until(() => window.Factory.Items[^1].State is "done" or "failed", "reel");
                var reel = window.Factory.Items[^1];
                Check(reel is { State: "done", File: { } finished } && await ReelEditor.ProbeAsync(finished, default) is { Width: 1080, Height: 1080, HasSound: true, Seconds: > 3.9 and < 4.2 }, "Two silent clips become one square reel of the right length" + (reel.Note is { } why ? ": " + why : ""));
                Check(!(await Page()).GetRawText().Contains(".mp4"), "A reel never shows a path on the PC either");
                var footage = window.Factory.Clip(begun)!;
                await Status(new { action = "remove", id = reel.Id });
                Check(!File.Exists(footage) && !File.Exists(footage + ".jpg"), "Deleting the last reel that uses a clip deletes the clip");
            }
            foreach (var style in ReelCaptions.Styles) using (var reply = await http.SendAsync(Request("/factory/file?caption=" + style.Id))) if (!reply.IsSuccessStatusCode || reply.Content.Headers.ContentType?.MediaType != "image/png") throw new InvalidOperationException("No example picture for " + style.Id);
            using (var reply = await http.SendAsync(Request("/factory/file?look=film"))) Check(reply.IsSuccessStatusCode && FactoryDirection.Looks.All(l => System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/AgentDeck;component/Phone/looks/{l.Id}.jpg")) is not null), "Every look has an example picture");

            // ---------- the skill's direction ----------
            if (Environment.GetEnvironmentVariable("AGENTDECK_CHECK_LOCAL_CATALOG") == "1")
            {
                await window.LookAtComfyAsync(ComfyUi.Local, null);
                var engines = (await Page()).GetProperty("engines").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
                Check(engines.Contains("comfy|Wan 2.2") && engines.Contains("comfy|LTX 2.5, with sound") && engines.Any(e => e!.StartsWith("comfy|") && e.Contains("Klein", StringComparison.OrdinalIgnoreCase)), "Local catalog lists Wan, LTX and Klein before rendering");
            }
            var brief = "";
            window.FactoryWriterForTests = b => { brief = b; return Task.FromResult("1. Maya opens the wall and stops\n2. Close on the old wire"); };
            var wrote = await Do(new { action = "write", idea = "Maya finds bad wiring", kind = "video", count = 2, seconds = 5, look = "clay" });
            Check(wrote.GetProperty("status").GetString() == "" && wrote.GetProperty("shots").GetArrayLength() == 2 && brief.Contains("Maya finds bad wiring") && brief.Contains("exactly 2 prompts") && brief.Contains("look: Clay") && brief.Contains(FactoryDirection.Rules(CapabilityRegistry.SkillVault).Trim()), "Write the shots uses the skill's rules and only fills the box");
            window.FactoryWriterForTests = _ => throw new IOException("offline");
            Check((await Do(new { action = "write", idea = "x" })).GetProperty("status").GetString()!.Contains("could not write them"), "A writer that fails says so");
            var lined = window.Factory.Items.Count;
            Check((await Do(new { action = "write", idea = " " })).GetProperty("status").GetString() != "" && window.Factory.Items.Count == lined, "Writing needs an idea and never makes anything by itself");
            await Do(new { action = "add", kind = "image", prompts = new[] { "directed" }, shape = "tall", engine = "auto", count = 1, look = "woodcut", camera = "close", light = "bogus" });
            Check(window.Factory.Items[^1] is { Look: "woodcut", Camera: "close", Light: null }, "A shot keeps its look and camera, and an unknown light is dropped");
            await Until(() => window.Factory.Items[^1].State is "done" or "failed", "directed shot");

            // ---------- a rented GPU ----------
            await FactoryVastChecks.RunAsync(window, store, await File.ReadAllBytesAsync(Picture(folder)), Check, Until, Do);

            // ---------- the PC window ----------
            var web = await window.OpenFactoryAsync() ?? throw new InvalidOperationException("The Content Factory window did not open.");
            async Task<string> Js(string script) => await web.CoreWebView2.ExecuteScriptAsync(script);
            var drawn = "false";
            for (var i = 0; i < 200 && drawn != "true"; i++) { drawn = await Js("!!document.querySelector('.drop')"); await Task.Delay(50); }
            Check(drawn == "true", "The PC window opens on your footage");
            await Js("location.hash = '/factory/shots'"); drawn = "false";
            for (var i = 0; i < 200 && drawn != "true"; i++) { drawn = await Js("!!document.querySelector('#f-prompt') && !!document.querySelector('.tile video')"); await Task.Delay(50); }
            Check(drawn == "true" && await Js("getComputedStyle(document.getElementById('tabs')).display") == "\"none\"" && await Js("document.getElementById('title').textContent") == "\"Content Factory\"", "The PC window shows the same page without the phone's tabs");
            var before = window.Factory.Items.Count;
            await Js("{ const p = document.getElementById('f-prompt'); p.value = 'from the pc'; p.dispatchEvent(new Event('input')); document.querySelector('.wide-go').click(); }");
            await Until(() => window.Factory.Items.Count == before + 1, "PC shot");
            Check(window.Factory.Items[^1].Prompt == "from the pc", "Make on the PC window puts a shot in the line");
            System.Windows.Window.GetWindow(web)!.Close();
        }
        finally { window.StopRemote(); try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    /// <summary>Serves the page until the file named by AGENTDECK_PHONE_STOP exists. AGENTDECK_FACTORY_SAMPLES is a folder of pictures and clips to fill the gallery with.</summary>
    private static async Task LiveAsync(MainWindow window, DeckStore store)
    {
        window.notify = new NotifySettings(Sounds: false, Flash: false);
        if (Environment.GetEnvironmentVariable("AGENTDECK_PHONE_THEME") is { Length: > 0 } theme) typeof(MainWindow).GetField("settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window, window.Field<Settings>("settings") with { Theme = theme });
        if (Environment.GetEnvironmentVariable("AGENTDECK_FACTORY_REAL") != "1")
            window.FactoryMakerForTests = async (_, _, say, ct) => { say("Drawing, step 9 of 26"); await Task.Delay(-1, ct); return ("", ""); };
        if (Environment.GetEnvironmentVariable("AGENTDECK_FACTORY_SAMPLES") is { Length: > 0 } samples)
        {
            var shots = Directory.GetFiles(samples).Where(f => !f.EndsWith(".small.jpg")).Order().Select((f, i) => (f.EndsWith(".mp4") ? Shot("Maya walks toward the camera on a rainy street at night, neon signs behind her", "kling") : Shot("Maya under a paper umbrella, soft window light, close up"))
                with { State = "done", File = f, Keep = i % 3 == 0, Maker = f.EndsWith(".mp4") ? "Wan 2.2" : "Animagine XL 4", Took = 190, Seed = 1200 + i, Shape = "tall", Engine = "auto" }).ToList();
            shots.Add(Shot("A wide valley at first light", state: "failed") with { Shape = "wide", Note = "ComfyUI ran out of graphics memory. Pick a smaller shape or close other apps." });
            shots.AddRange([Shot("Maya waves from the balcony"), Shot("The cat looks up"), Shot("The street from above")]);
            store.Save("factory-items", shots);
            store.Save("factory-characters", new List<FactoryCharacter> { new("maya", "Maya", "Woman, 28, short curly black hair, green eyes, denim jacket", Directory.GetFiles(samples, "*.png").FirstOrDefault()), new("rex", "Rex", "Old brown dog with a red collar", null) });
        }
        if (Environment.GetEnvironmentVariable("AGENTDECK_FACTORY_WRITER") is { } writer) typeof(MainWindow).GetField("roster", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(window, new Roster(writer == "codex", writer == "claude", []));
        window.RemoteOwner = Owner;
        window.RemotePeerTrusted = (_, _) => true;
        window.StartRemote();
        _ = window.Factory.RunAsync();
        Console.WriteLine("LIVE " + MainWindow.RemotePort);
        var stop = Environment.GetEnvironmentVariable("AGENTDECK_PHONE_STOP")!;
        for (var i = 0; i < 8000 && !File.Exists(stop); i++) await Task.Delay(250);
        window.StopRemote();
    }
}
