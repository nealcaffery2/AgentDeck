using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace AgentDeck;

/// <summary>A model served by an OpenAI-compatible server on this PC (LM Studio, Lemonade, llama.cpp's llama-server).</summary>
internal sealed record OpenAiServer(string Profile, Uri Base, string Model);

/// <summary>Local OpenAI-compatible servers, off until the user lists one in Settings. Idea and default ports from OpenJarvis
/// (engine/openai_compat_engines.py at 5d8352a, Apache-2.0); this is a fresh C# implementation. Only loopback addresses are accepted
/// and redirects are refused, so a listed server can never turn into a cloud call.</summary>
internal static class LocalServers
{
    public static readonly (string Profile, string Url)[] Known =
    [
        ("LM Studio", "http://127.0.0.1:1234/v1/"),
        ("Lemonade", "http://127.0.0.1:13305/v1/"),
        ("Lemonade", "http://127.0.0.1:8000/api/v1/"),
        ("llama.cpp server", "http://127.0.0.1:8080/v1/"),
    ];

    /// <summary>Addresses from Settings. Empty means the feature is off.</summary>
    public static string[] Urls { get; set; } = [];

    /// <summary>The server's base address with a trailing slash, or null when it is not an http address on this PC.</summary>
    public static Uri? Parse(string text)
    {
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !uri.IsLoopback || uri.UserInfo.Length > 0) return null;
        var path = uri.AbsolutePath.EndsWith('/') ? uri.AbsolutePath : uri.AbsolutePath + "/";
        return new UriBuilder(uri.Scheme, uri.Host, uri.Port, path).Uri;
    }

    public static string ProfileOf(Uri server) =>
        Known.FirstOrDefault(k => Parse(k.Url) is { } known && known.Port == server.Port && known.AbsolutePath == server.AbsolutePath).Profile ?? "Local server";

    private static HttpClient Client(Uri server, TimeSpan timeout) =>
        new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { BaseAddress = server, Timeout = timeout };

    /// <summary>Models each listed server offers. A server that is down or answers with something else is skipped, never replaced.</summary>
    public static async Task<LocalModel[]> DiscoverAsync(IEnumerable<string> urls, CancellationToken ct)
    {
        var servers = urls.Select(Parse).OfType<Uri>().DistinctBy(u => u.AbsoluteUri).ToArray();
        var found = await Task.WhenAll(servers.Select(server => ModelsAsync(server, ct)));
        return [.. found.SelectMany(models => models)];
    }

    private static async Task<LocalModel[]> ModelsAsync(Uri server, CancellationToken ct)
    {
        try
        {
            using var http = Client(server, TimeSpan.FromSeconds(3));
            var list = await http.GetFromJsonAsync<JsonElement>("models", ct);
            var profile = ProfileOf(server);
            return [.. list.Get("data").Items().Select(m => m.Str("id")).OfType<string>().Where(id => id.Length is > 0 and <= 200).Distinct()
                .Select(id => new LocalModel($"{profile} · {id}", ["completion"], Device: profile + " on this PC") { Server = new(profile, server, id) })];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or InvalidOperationException or OperationCanceledException) { return []; } // the caller checks its own cancellation
    }

    /// <summary>Frees LM Studio's loaded models before Ollama loads one. Lemonade and llama-server have no unload, so they are left alone.</summary>
    public static async Task UnloadAsync()
    {
        if (!Urls.Any(u => Parse(u) is { } server && ProfileOf(server) == "LM Studio") || ToolPath.Find("lms") is not { } lms) return;
        try
        {
            using var unload = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lms, "unload --all") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            if (unload is null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await unload.WaitForExitAsync(timeout.Token); } catch (OperationCanceledException) { unload.Kill(true); }
        }
        catch (System.ComponentModel.Win32Exception) { } // lms not runnable: LM Studio's own idle timeout still applies
    }

    /// <summary>The known servers that answer right now, for the Detect button.</summary>
    public static async Task<string[]> DetectAsync(CancellationToken ct)
    {
        var answered = await Task.WhenAll(Known.Select(async k => (await ModelsAsync(Parse(k.Url)!, ct)).Length > 0 ? k.Url : null));
        return [.. answered.OfType<string>()];
    }

    public static async Task<AgentResult> RunAsync(LocalModel model, string prompt, Attachment[] images, Action<string> delta, CancellationToken ct, object? schema)
    {
        var server = model.Server ?? throw new InvalidOperationException("This model is not served by a local server.");
        if (images.Length != 0) throw new InvalidOperationException("This local server route supports text input.");
        if (Parse(server.Base.AbsoluteUri) is null) throw new UnauthorizedAccessException("Local servers must be on this PC.");
        using var slot = await OllamaClient.AcquireInferenceSlotAsync(ct, "server"); // one GPU: never two local generations or resident models at once
        using var http = Client(server.Base, Timeout.InfiniteTimeSpan);
        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = JsonContent.Create(new
            {
                model = server.Model,
                messages = new[] { new { role = "user", content = LocalSkills.Augment(prompt) } },
                stream = true,
                stream_options = new { include_usage = true },
                temperature = 0.2,
                response_format = schema is null ? null : new { type = "json_schema", json_schema = new { name = "result", schema } }
            }, options: new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull })
        };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            string? message = null;
            try { message = JsonDocument.Parse(body).RootElement.Get("error") is var e && e.ValueKind == JsonValueKind.String ? e.GetString() : e.Str("message"); }
            catch (JsonException) { }
            // A context overflow is told apart from a missing ability (OpenJarvis' typed context-length error); nothing is retried here silently.
            var text = $"{server.Profile}: {TextSafety.Clean(message ?? response.ReasonPhrase ?? response.StatusCode.ToString())}";
            if (message?.Contains("context", StringComparison.OrdinalIgnoreCase) == true) throw new InvalidOperationException(text + " (context length)");
            throw new HttpRequestException($"{server.Profile}: {TextSafety.Clean(message ?? response.ReasonPhrase ?? response.StatusCode.ToString())}", null, response.StatusCode);
        }
        return await LocalInference.ReadCompletionAsync(response, delta, ct, server.Profile);
    }
}
