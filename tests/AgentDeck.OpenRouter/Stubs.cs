using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentDeck;

internal enum Agent { Codex, Claude, Ollama, Droid, Hermes, Gemini, Grok, Ultron }
internal enum Tier { Light, Standard, Heavy }
internal enum ToolTarget { Embedded, PersonalBrowser, RemoteComputer }

internal sealed record Attachment(string Name, string Path, long Bytes, int Width, int Height);

internal sealed record Settings(bool ClaudePaused = true, bool CodexPaused = false, string Mode = "Automatic balanced",
    string? LocalModel = null, bool SetupComplete = false, bool LocalPaused = false, Agent ManualAgent = Agent.Codex, bool ClaudeCreditsOff = false, string PermissionMode = "Ask", int ObjectiveConcurrency = 2, bool BrowserAccess = false, string? LibraryPath = null, int SwitchAtPercent = 90, string[]? OffModels = null,
    bool AllowPaidApiAuto = false, bool PreferSubscriptions = false, bool GoingDark = false, bool GoingDarkAllowRental = false);

internal sealed record Roster(bool Codex, bool Claude, LocalModel[] Models, bool Gemini = false, bool Grok = false);

internal sealed record TaskNeeds(bool Vision)
{
    public static TaskNeeds Analyze(string text, string? prior, bool vision) => new(vision);
}

internal static class Vault
{
    public static string? Key(string name) => Environment.GetEnvironmentVariable(name);
}

internal static class LocalSkills
{
    public static string Augment(string prompt, string? root = null, LocalModel? student = null) => prompt;
}

internal static class LocalInference
{
    internal static async Task<AgentResult> ReadCompletionAsync(HttpResponseMessage response, Action<string> delta, CancellationToken ct, string source = "llama.cpp", bool structured = false)
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var text = new StringBuilder();
        int? input = null, output = null;
        string? finish = null;
        while (await reader.ReadLineAsync(ct) is string line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]")
            {
                var answer = structured ? text.ToString() : TextSafety.Answer(text.ToString());
                if (string.IsNullOrWhiteSpace(text.ToString()) || finish != "length" && string.IsNullOrWhiteSpace(answer))
                    throw new InvalidOperationException($"{source} returned no answer.");
                return new AgentResult(TextSafety.Clean(answer), input, output);
            }
            using var document = JsonDocument.Parse(data);
            var chunk = document.RootElement;
            if (chunk.Get("choices").Items().FirstOrDefault().Get("delta").Str("content") is { Length: > 0 } content)
            {
                text.Append(content);
                delta(content);
            }
            finish = chunk.Get("choices").Items().FirstOrDefault().Str("finish_reason") ?? finish;
            input = chunk.Get("usage").Int("prompt_tokens") ?? input;
            output = chunk.Get("usage").Int("completion_tokens") ?? output;
        }
        throw new InvalidOperationException($"{source} stream ended before completion.");
    }
}

internal static class LocalServers
{
    internal static bool HostedApi(OpenAiServer server) => Venice.Hosted(server) || OpenRouter.Hosted(server);

    internal static System.Text.Json.Nodes.JsonArray OpenAiHistory(IEnumerable<object> messages)
    {
        var history = new System.Text.Json.Nodes.JsonArray();
        foreach (var raw in messages)
        {
            var message = System.Text.Json.JsonSerializer.SerializeToNode(raw)!.AsObject();
            if (message["audio"] is System.Text.Json.Nodes.JsonArray clips)
            {
                message.Remove("audio");
                if (clips.Count > 0)
                {
                    var parts = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["type"] = "text", ["text"] = message["content"]?.GetValue<string>() ?? "" });
                    foreach (var clip in clips.OfType<System.Text.Json.Nodes.JsonObject>())
                        parts.Add(new System.Text.Json.Nodes.JsonObject { ["type"] = "input_audio", ["input_audio"] = new System.Text.Json.Nodes.JsonObject { ["data"] = clip["data"]?.DeepClone(), ["format"] = clip["format"]?.DeepClone() } });
                    message["content"] = parts;
                }
            }
            history.Add(message);
        }
        return history;
    }
}

internal static class GoingDark
{
    internal static bool OnPc(LocalModel model) => model.Source == "local";
}

internal static class RuntimeAttestation
{
    internal static Task<string?> LocalDispatchBlockerAsync(LocalModel model, Uri ollama, CancellationToken ct) =>
        Task.FromResult(model.Source != "local" ? $"{model.Label} runs on another computer and this chat is local only." : null);
}

internal static class ModelCatalog
{
    internal static string ProviderOf(string modelName) =>
        modelName.StartsWith("OpenRouter · ", StringComparison.Ordinal) ? "OpenRouter" : modelName.StartsWith("Venice · ", StringComparison.Ordinal) ? "Venice" : "Other local";

    internal static string[] LocalTags(LocalModel m) => new[]
    {
        m.Vision ? "Vision" : null, m.Capabilities.Contains("image") ? "Image" : null, m.Capabilities.Contains("speech") ? "Speech" : null,
        m.Capabilities.Contains("audio") ? "Audio" : null, UsagePreference.Price(m),
    }.OfType<string>().ToArray();
}

internal static class CapabilityRouter
{
    internal static string? Exclusion(LocalModel m, Settings settings, TaskNeeds needs) =>
        !m.Completion ? "cannot chat" : needs.Vision && !m.Vision ? "cannot read images" : null;
}

internal static class ImageGeneration
{
    internal static bool UsesComfy(ImageProvider provider, string goal, string? model, bool continuing, bool installed, bool codexAllowed, bool preferLocal = false) =>
        !OpenRouter.WantsImage(model, goal);
}

internal sealed record ImageProvider(bool On = false, string Url = "", string Model = "", string ProtectedKey = "");

internal static class Venice
{
    internal const string Source = "venice";
    internal static readonly Uri Base = new("https://api.venice.ai/api/v1/");
    internal static bool Hosted(OpenAiServer server) => server.Key is not null && server.Base.Host == Base.Host;
    internal static HttpClient Client(string key, TimeSpan timeout, HttpMessageHandler? handler = null, Uri? baseUri = null)
    {
        var http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = baseUri ?? Base, Timeout = timeout };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return http;
    }
}

internal static class Wire
{
    public static JsonElement Get(this JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) ? value : default;
    public static string? Str(this JsonElement node, string key) =>
        node.Get(key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    public static int? Int(this JsonElement node, string key) =>
        node.Get(key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;
    public static IEnumerable<JsonElement> Items(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray().ToArray() : [];
}

internal static partial class TextSafety
{
    [GeneratedRegex(
        @"(?im)-----BEGIN [^-]*PRIVATE KEY-----[\s\S]*?-----END [^-]*PRIVATE KEY-----|\b(?:sk-(?:ant-|proj-)?[A-Za-z0-9_-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[A-Z0-9]{16}|eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,})\b|(?<=Bearer )[A-Za-z0-9._~-]{12,}|(?<=(?:api[_-]?key|password|secret|access[_-]?token)[ \t]{0,8}[=:][ \t]{0,8})[^\s,;]{8,}")]
    private static partial Regex Secrets();
    public static string Clean(string text) => Secrets().Replace(text, "[redacted]");
    public static string Answer(string text)
    {
        var end = text.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (end >= 0) return text[(end + "</think>".Length)..].Trim();
        var start = text.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
        return start >= 0 ? text[..start].Trim() : text;
    }
}
