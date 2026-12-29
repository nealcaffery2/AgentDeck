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

        // ---------- the line ----------
        var gates = new Dictionary<string, TaskCompletionSource>(); var making = 0; var most = 0; var sent = new List<string>();
        async Task<(string, string)> Make(FactoryItem item, FactoryCharacter? who, Action<string> say, CancellationToken ct)
        {
            if (item.Rented) return await window.MakeShotAsync(item, who, say, ct);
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
