using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentDeck;

/// <summary>Content Factory on a rented GPU, start to end, against a stand-in Vast.ai and a stand-in ComfyUI behind real HTTPS. Nothing is rented.</summary>
internal static class FactoryVastChecks
{
    private sealed class FakeVast(int port) : HttpMessageHandler
    {
        public readonly List<JsonNode> Rented = []; public readonly List<string> Ended = []; public JsonNode? Query; public string Status = "running"; public bool RefuseFirst;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath; var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(ct));
            HttpResponseMessage Say(string json, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(json) };
            if (path.EndsWith("/bundles/"))
            {
                Query = body;
                static string Offer(int id, double price, double perGb, string where) => $$"""{"id":{{id}},"gpu_name":"RTX 5090","gpu_ram":32607,"dph_total":{{price}},"inet_down":1500,"inet_down_cost":{{perGb}},"geolocation":"{{where}}"}""";
                return Say($$"""{"offers":[{{Offer(1, 0.40, 0.001, "China, CN")}},{{Offer(2, 0.50, 0.05, "Texas, US")}},{{Offer(3, 0.60, 0.002, "Alberta, CA")}},{{Offer(4, 0.70, 0.002, "Ohio, US")}}]}""");
            }
            if (request.Method == HttpMethod.Put)
            {
                if (RefuseFirst) { RefuseFirst = false; return Say("""{"error":"no_such_ask"}""", HttpStatusCode.Gone); }
                body!["ask"] = path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1]; Rented.Add(body); return Say($$"""{"success":true,"new_contract":{{900 + Rented.Count}}}""");
            }
            if (request.Method == HttpMethod.Delete) { Ended.Add(path.Trim('/').Split('/')[^1]); return Say("""{"success":true}"""); }
            if (path.Contains("/v1/")) return Say("""{"instances":[]}""");
            return Say($$"""{"instances":{"actual_status":"{{Status}}","public_ipaddr":"127.0.0.1","ports":{"8188/tcp":[{"HostPort":"{{port}}"}] } } }""");
        }
    }

    /// <summary>ComfyUI as a rented machine serves it: HTTPS with its own certificate, nothing without the token.</summary>
    private sealed class FakeComfy : IDisposable
    {
        private readonly TcpListener tcp = new(IPAddress.Loopback, 0); private readonly X509Certificate2 cert; private readonly byte[] png;
        public readonly List<string> Graphs = []; public int Refused, Uploads; public string Token = "";
        public int Port => ((IPEndPoint)tcp.LocalEndpoint).Port;
        public FakeComfy(byte[] png)
        {
            this.png = png;
            using var rsa = RSA.Create(2048);
            using var made = new CertificateRequest("CN=vast", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
            cert = new(made.Export(X509ContentType.Pfx)); tcp.Start();
            _ = Task.Run(async () => { try { while (true) { var socket = await tcp.AcceptTcpClientAsync(); _ = Task.Run(() => AnswerAsync(socket)); } } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { } });
        }
        private async Task AnswerAsync(TcpClient socket)
        {
            using var _ = socket;
            try
            {
                using var tls = new System.Net.Security.SslStream(socket.GetStream());
                await tls.AuthenticateAsServerAsync(cert);
                var got = new MemoryStream(); var buffer = new byte[65536]; int end, length;
                do { var n = await tls.ReadAsync(buffer); if (n == 0) return; got.Write(buffer, 0, n); end = Encoding.ASCII.GetString(got.ToArray()).IndexOf("\r\n\r\n", StringComparison.Ordinal); } while (end < 0);
                var head = Encoding.ASCII.GetString(got.ToArray(), 0, end);
                length = head.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) is { } line ? int.Parse(line[15..]) : 0;
                while (head.Contains("chunked", StringComparison.OrdinalIgnoreCase) ? !Encoding.ASCII.GetString(got.ToArray()).EndsWith("0\r\n\r\n") : got.Length < end + 4 + length) { var n = await tls.ReadAsync(buffer); if (n == 0) return; got.Write(buffer, 0, n); }
                var ask = head.Split(' ')[1]; var text = Encoding.UTF8.GetString(got.ToArray(), end + 4, (int)got.Length - end - 4);
                var (status, body) = ("200 OK", "{}"u8.ToArray());
                if (!head.Contains("Authorization: Bearer " + Token, StringComparison.OrdinalIgnoreCase)) { Refused++; status = "401 Unauthorized"; }
                else if (ask == "/upload/image") { Uploads++; body = """{"name":"start.png"}"""u8.ToArray(); }
                else if (ask == "/prompt" && head.StartsWith("POST")) { lock (Graphs) Graphs.Add(text); body = Encoding.UTF8.GetBytes($$"""{"prompt_id":"p{{Graphs.Count}}"}"""); }
                else if (ask.StartsWith("/history/")) body = Encoding.UTF8.GetBytes($$"""{"{{ask[9..]}}":{"status":{"status_str":"success","completed":true},"outputs":{"9":{"images":[{"filename":"{{(Graphs[int.Parse(ask[10..]) - 1].Contains("SaveVideo") ? "a.mp4" : "a.png")}}"}] } } } }""");
                else if (ask.StartsWith("/view")) body = ask.Contains(".mp4") ? [0, 0, 0, 24, .. "ftypisom"u8, .. new byte[40]] : png;
                await tls.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n")); await tls.WriteAsync(body);
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException) { } // a first contact that only wants the certificate
        }
        public void Dispose() { tcp.Stop(); cert.Dispose(); }
    }

    internal static async Task RunAsync(MainWindow window, DeckStore store, byte[] png, Action<bool, string> Check, Func<Func<bool>, string, Task> Until, Func<object, Task<JsonElement>> Do)
    {
        // ---------- pieces ----------
        Check(VastStudio.H3Frames(5) == 124 && VastStudio.H3Frames(10) % 17 == 5 && VastStudio.Seconds("vast|wan", 10) == 5 && VastStudio.Seconds("vast|h3", 2) == 5, "Each rented model gets a length it was trained on");
        var machine = JsonSerializer.SerializeToNode(VastStudio.Machine("tok", ["wan-words", "wan-picture"], TimeSpan.FromHours(1), "x"))!;
        var downloads = machine["env"]!["PROVISIONING_DOWNLOADS"]!.ToString().Split(',');
        var timer = machine["env"]!["PROVISIONING_POST_COMMANDS"]!.ToString();
        Check(downloads.Length == 10 && downloads.All(d => d.StartsWith("https://huggingface.co/Comfy-Org/") && d.Split('|')[1].StartsWith("/workspace/ComfyUI/models/")) && !downloads.Any(d => d.Contains(';')), "Two kinds of clip share the files they have in common");
        Check(timer.IndexOfAny([',', ';']) < 0 && Encoding.ASCII.GetString(Convert.FromBase64String(timer.Split(' ')[1])).Contains("sleep 3600; vastai destroy instance $CONTAINER_ID"), "The machine carries its own timer that ends the rental");
        Check(((JsonObject)machine["env"]!).Count(k => k.Key.StartsWith("-p ")) == 1 && machine["env"]!["ENABLE_AUTH"]!.ToString() == "true" && machine["env"]!["PROVISIONER_FAILURE_ACTION"]!.ToString() == "destroy", "Only the guarded ComfyUI port is published, and a failed setup ends itself");

        // AGENTDECK_FACTORY_GRAPHS is a folder to write the graphs to, for a real ComfyUI to validate (POST /prompt).
        if (Environment.GetEnvironmentVariable("AGENTDECK_FACTORY_GRAPHS") is { Length: > 0 } to)
            foreach (var picture in new[] { null, "start.png" })
            {
                var name = picture is null ? "-words.json" : "-picture.json";
                File.WriteAllText(Path.Combine(to, "klein" + name), JsonSerializer.Serialize(ImageGeneration.ComfyGraph("flux-2-klein-4b.safetensors", new("a cat", "", "portrait", 7), picture)));
                foreach (var engine in new[] { "wan", "h3" }) File.WriteAllText(Path.Combine(to, engine + name), JsonSerializer.Serialize(VastStudio.Graph("vast|" + engine, new("a cat", "", 5, "9:16", 7), picture)));
            }

        using var comfy = new FakeComfy(png);
        using var vast = new FakeVast(comfy.Port);
        var (http, poll, linger) = (GpuRental.Http, MainWindow.VastPoll, VastStudio.Linger);
        object Shot(string engine, string[] prompts, string? price = null, string? character = null) => new { action = "add", kind = engine == "vast|klein" ? "image" : "video", prompts, engine, price, character, shape = "tall", seconds = 5 };
        string Status(JsonElement e) => e.GetProperty("status").GetString()!;
        Task Settled(string what) => Until(() => window.Factory.Items.All(i => i.State is "done" or "failed" or "stopped"), what);
        try
        {
            Check(Status(await Do(Shot("vast|klein", ["a"]))).Contains("Vast.ai key"), "Renting without a key says what to add");
            GpuRental.Http = new HttpClient(vast); MainWindow.VastPoll = TimeSpan.FromMilliseconds(20);
            store.Save("gpu-key:Vast.ai", Connectors.Protect("vast-key"));

            var before = window.Factory.Items.Count;
            var ask = await Do(Shot("vast|klein", ["a", "b"]));
            var price = ask.GetProperty("price").GetString()!;
            Check(vast.Rented.Count == 0 && window.Factory.Items.Count == before && ask.GetProperty("warning").GetString()!.Contains("$0.60 an hour") && ask.GetProperty("yes").GetString() == "Allow up to " + price, "Renting shows the hourly price and the most it can cost, and rents nothing yet");
            Check(vast.Query!["gpu_name"]!["eq"]!.ToString() == "RTX 5090", "Vast is asked for the GPU by the name it lists");
            Check((await Do(Shot("vast|klein", ["a", "b"], "$0.10"))).TryGetProperty("warning", out _) && vast.Rented.Count == 0, "A yes to a smaller limit is not a yes");

            // The token is only known once the machine is asked for, as on Vast.
            var learn = Until(() => vast.Rented.Count == 1, "a rental"); vast.RefuseFirst = true;
            Check((await Do(Shot("vast|klein", ["a", "b"], price))).TryGetProperty("added", out _), "A yes to the limit puts the list in line");
            await learn; comfy.Token = vast.Rented[0]["env"]!["WEB_PASSWORD"]!.ToString();
            await Settled("rented pictures");
            var made = window.Factory.Items.Skip(before).ToArray();
            Check(made.Length == 2 && made.All(i => i is { State: "done", File: not null, Maker: "FLUX.2 Klein, rented" }), "Pictures made on the rented GPU land in the gallery");
            Check(vast.Rented.Count == 1 && vast.Rented[0]["ask"]!.ToString() is "4" or "2", "A machine someone else took is skipped, and one machine makes the whole list");
            Check(window.FactoryRental is { Url.Length: > 0, Until: not null } && window.Budget().Allowed > 0 && vast.Ended.Count == 0, "The machine stays a few minutes for another try");

            var more = await Do(Shot("vast|klein", ["c"]));
            Check(more.GetProperty("warning").GetString()!.Contains("still on") && vast.Rented.Count == 1, "A machine that is still on is offered without paying for setup again");
            VastStudio.Linger = TimeSpan.Zero;
            await window.WatchFactoryRentalAsync();
            Check(vast.Ended.SequenceEqual(["901"]) && window.FactoryRental is null, "An idle rental ends by itself");
            await window.WatchFactoryRentalAsync();
            Check(window.Budget() is { Allowed: 0, Runs.Length: 0 }, "What was agreed for one list does not carry over to the next");
            VastStudio.Linger = linger;

            async Task Rent(string engine, string[] prompts, string? who = null)
            {
                var agreed = (await Do(Shot(engine, prompts, character: who))).GetProperty("price").GetString(); var had = vast.Rented.Count;
                await Do(Shot(engine, prompts, agreed, who));
                await Until(() => vast.Rented.Count > had, "a rental"); comfy.Token = vast.Rented[^1]["env"]!["WEB_PASSWORD"]!.ToString();
            }
            var maya = window.Factory.Characters.First(c => c.Picture is not null).Id;
            await Rent("vast|wan", ["she waves"], maya); await Settled("a rented clip");
            Check(window.Factory.Items[^1] is { State: "done", Maker: "Wan 2.2 14B, rented" } i1 && i1.File!.EndsWith(".mp4") && comfy.Uploads == 1 && comfy.Graphs[^1].Contains("WanImageToVideo") && comfy.Graphs[^1].Contains("i2v_high_noise"), "A character's clip starts from their picture on the rented GPU");
            await Rent("vast|h3", ["rain on a tin roof"]); await Settled("an H3 clip");
            Check(window.Factory.Items[^1].State == "done" && comfy.Graphs[^1].Contains("MiniMaxH3ImageToVideo") && vast.Ended.Contains("902") && vast.Rented.Count == 3, "Another model ends the old machine before it rents the next");
            Check(Status(await Do(new { action = "release" })) == "" && window.FactoryRental is null && vast.Ended.Contains("903"), "End rental ends it now");

            vast.Status = "exited";
            await Rent("vast|klein", ["d", "e"]); await Until(() => window.Factory.Paused && window.Factory.Items[^2].State == "failed", "pause");
            Check(vast.Ended.Contains("904") && window.FactoryRental is null && vast.Rented.Count == 4 && window.Factory.Items[^2] is { State: "failed", Note: { } why } && why.Contains("billing has ended") && window.Factory.Items[^1].State == "waiting", "A machine that will not start is ended, says so, and does not lead to another rental");
            await Do(new { action = "clear" }); vast.Status = "running"; await Do(new { action = "resume" });

            await window.WatchFactoryRentalAsync();
            store.Save("factory-vast", new VastBudget(0.05, []));
            window.Factory.Add([new(Guid.NewGuid().ToString("N"), "image", "f", "tall", 5, "vast|klein", DateTimeOffset.Now)]);
            await Settled("limit");
            Check(window.Factory.Items[^1] is { State: "failed", Note: { } limit } && limit.Contains("limit you agreed to") && vast.Rented.Count == 4, "Nothing is rented past the agreed limit");
            Check(comfy.Refused > 0 || comfy.Graphs.Count == 4, "Every request to the machine carries its token");
        }
        finally { (GpuRental.Http, MainWindow.VastPoll, VastStudio.Linger) = (http, poll, linger); store.Save("gpu-key:Vast.ai", ""); store.Save("factory-vast", new VastBudget(0, [])); }
    }
}
