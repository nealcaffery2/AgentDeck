using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AgentDeck;

/// <summary>The PC-friendliness sweep: no silent installs, no orphaned helpers, no repeated disk scans, no files left to pile up. No network.</summary>
internal static class SweepPerfChecks
{
    public static async Task RunAsync()
    {
        var defaults = new Settings();
        Require(!defaults.BrainSearch && !defaults.CaptureChats, "A new install starts with second brain search and chat capture off");

        ProcessJob.Start();
        ProcessJob.Add(null);
        if (OperatingSystem.IsWindows())
        {
            Require(ProcessJob.Ready, "Windows gets one job object that ends AgentDeck's helpers with it");
            using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
            ProcessJob.Add(child); // must not throw, even when the child is already gone
            child.WaitForExit();
            ProcessJob.Add(child);
        }

        var root = Path.Combine(Path.GetTempPath(), "AgentDeck-sweep", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var first = CapabilityRegistry.DiscoverCached(null);
            Require(ReferenceEquals(first, CapabilityRegistry.DiscoverCached(null)) && ReferenceEquals(first, CapabilityRegistry.Cached(null)),
                "Typing after / reuses one skill scan instead of reading every SKILL.md per keystroke");

            // Startup cleanup: old screenshots and PDF text extracts go; new ones and other attachments stay.
            var shots = Directory.CreateDirectory(Path.Combine(root, "browser-shots")).FullName;
            var attachments = Directory.CreateDirectory(Path.Combine(root, "attachments")).FullName;
            string Aged(string path, int days) { File.WriteAllText(path, "x"); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days)); return path; }
            var oldShot = Aged(Path.Combine(shots, "old.png"), 40);
            var newShot = Aged(Path.Combine(shots, "new.png"), 2);
            var oldText = Aged(Path.Combine(attachments, "a.pdf.txt"), 40);
            var oldImage = Aged(Path.Combine(attachments, "b.png"), 40);
            Require(App.PruneOldFiles(root, DateTime.UtcNow.AddDays(-30)) == 2 && !File.Exists(oldShot) && !File.Exists(oldText) && File.Exists(newShot) && File.Exists(oldImage),
                "Startup prunes month-old browser shots and PDF text extracts only");

            // Mesh records older than a week are cleared; worker offers and recent jobs stay.
            var team = Directory.CreateDirectory(Path.Combine(root, "team", "agentdeck-workers")).FullName;
            var staleRequest = Aged(Path.Combine(team, $"request-{Guid.NewGuid():N}.json"), 9);
            var staleResult = Aged(Path.Combine(team, $"result-{Guid.NewGuid():N}.json"), 9);
            var freshRequest = Aged(Path.Combine(team, $"request-{Guid.NewGuid():N}.json"), 1);
            var offer = Aged(Path.Combine(team, "worker-abcdef12.json"), 30);
            Require(TeamWorkers.Prune(Path.Combine(root, "team"), DateTime.UtcNow.AddDays(-7)) == 2 && !File.Exists(staleRequest) && !File.Exists(staleResult)
                && File.Exists(freshRequest) && File.Exists(offer), "Week-old mesh requests and results are deleted; offers and fresh jobs stay");

            // Team chat polling reads files only when another PC's file changed.
            var chat = Directory.CreateDirectory(TeamChat.Dir(Path.Combine(root, "team"))).FullName;
            File.WriteAllText(Path.Combine(chat, "chat-11111111.jsonl"), "");
            var before = TeamChat.Stamp(Path.Combine(root, "team"), "22222222");
            File.WriteAllText(Path.Combine(chat, "chat-22222222.jsonl"), "{}");
            var ownWrite = TeamChat.Stamp(Path.Combine(root, "team"), "22222222");
            File.WriteAllText(Path.Combine(chat, "chat-11111111.jsonl"), "{}\n");
            Require(before == ownWrite && ownWrite != TeamChat.Stamp(Path.Combine(root, "team"), "22222222"), "Team chat skips the read until another PC's file changes");

            // qmd re-embeds only after the notes change; captured chats carry no keys.
            var vault = Directory.CreateDirectory(Path.Combine(root, "vault")).FullName;
            Directory.CreateDirectory(Path.Combine(vault, "wiki"));
            File.WriteAllText(Path.Combine(vault, "wiki", "a.md"), "one");
            var stamp = SecondBrainServices.VaultStamp(vault);
            Require(stamp == SecondBrainServices.VaultStamp(vault), "An unchanged vault keeps its stamp, so embedding is skipped");
            File.AppendAllText(Path.Combine(vault, "wiki", "a.md"), " two");
            Require(stamp != SecondBrainServices.VaultStamp(vault), "An edited note changes the stamp, so the vault is embedded again");
            Directory.CreateDirectory(Path.Combine(vault, "raw"));
            SecondBrainServices.Capture(vault, "c1", "Keys", [new Entry("You", "my key is sk-ant-abcdefghijklmnopqrstuvwxyz0123", [], DateTimeOffset.Now)], null);
            var captured = File.ReadAllText(Directory.GetFiles(Path.Combine(vault, "raw", "agentdeck"))[0]);
            Require(captured.Contains("[redacted]") && !captured.Contains("sk-ant-abcdef"), "Chat capture redacts keys before writing raw/");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { }
        }

        // Updates: the published SHA-256 is read from the release asset.
        var hash = new string('a', 64);
        var release = JsonDocument.Parse($$"""{"assets":[{"name":"other.zip","digest":"sha256:{{new string('b', 64)}}"},{"name":"AgentDeck-Setup.exe","digest":"sha256:{{hash}}"}]}""").RootElement;
        Require(MainWindow.SetupDigest(release) == hash && MainWindow.SetupDigest(JsonDocument.Parse("""{"assets":[{"name":"AgentDeck-Setup.exe"}]}""").RootElement) is null,
            "The installer's checksum comes from its own release asset, and a release without one reads as unverified");

        // Images: ComfyUI is found by its /system_stats answer, gpt-image gets no response_format, and provider errors are shown.
        using (var comfy = new Fixture(HttpStatusCode.OK, """{"system":{"os":"nt"},"devices":[]}"""))
            Require(await ImageGeneration.IsComfyAsync(new Uri("http://127.0.0.1:8000/"), comfy, CancellationToken.None) && comfy.Paths[0] == "/system_stats", "ComfyUI on any port is recognized");
        using (var refused = new Fixture(HttpStatusCode.BadRequest, """{"error":{"message":"Unknown parameter: response_format"}}"""))
        {
            var message = "";
            try { await ImageGeneration.GenerateAsync(new ImageProvider(true, "https://api.example.com/v1/", "gpt-image-1"), "A barn", Path.GetTempPath(), CancellationToken.None, refused); }
            catch (InvalidOperationException ex) { message = ex.Message; }
            Require(!refused.Bodies[^1].Contains("response_format") && message.Contains("Unknown parameter"), "gpt-image requests omit response_format and a refusal shows the provider's reason");
        }
        using (var dalle = new Fixture(HttpStatusCode.OK, """{"data":[{"b64_json":"iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aT1sAAAAASUVORK5CYII="}]}"""))
        {
            var image = await ImageGeneration.GenerateAsync(new ImageProvider(true, "https://api.example.com/v1/", "dall-e-3"), "A barn", Path.GetTempPath(), CancellationToken.None, dalle);
            Require(dalle.Bodies[^1].Contains("\"response_format\":\"b64_json\"") && File.Exists(image), "Other image models still ask for base64");
            File.Delete(image);
        }
    }

    private sealed class Fixture(HttpStatusCode status, string reply) : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        public readonly List<string> Bodies = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
            // Only the image call gets the canned reply; a ComfyUI probe on a non-ComfyUI provider sees a 404.
            var probe = request.RequestUri.AbsolutePath.EndsWith("/system_stats", StringComparison.Ordinal);
            return probe && !reply.Contains("\"system\"") ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(status) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
