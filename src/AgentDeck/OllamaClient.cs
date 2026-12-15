using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentDeck;

internal sealed record LocalModel(string Name, string[] Capabilities, string? Family = null, string Source = "local", string Device = "This computer", long Bytes = 0, double Parameters = 0, int ContextTokens = 0, bool Loaded = false, double LatencyMs = 0)
{
    public string Id => Source == "local" ? Name : Source + "::" + Name;
    /// <summary>Set for a .gguf file run by AgentDeck's own llama.cpp runtime, with no Ollama involved.</summary>
    public string? GgufPath { get; init; }
    /// <summary>Set for a model served by an OpenAI-compatible server on this PC (LocalServers).</summary>
    public OpenAiServer? Server { get; init; }
    /// <summary>False for the plain GGUF runtime and local servers, which have no Ollama tool calling or model management.</summary>
    public bool ViaOllama => GgufPath is null && Server is null;
    public string Label => Source == "local" ? Name : Name + " @ " + Device;
    public bool Vision => Capabilities.Contains("vision");
    public bool Completion => Capabilities.Contains("completion");
    // Imported Gemma 4 GGUFs can accept think=false without advertising thinking.
    public bool CanDisableThinking => Capabilities.Contains("thinking") || Family == "gemma4";
    public override string ToString() => $"{Name}  ·  {string.Join(", ", Capabilities)}";
}

internal static class OllamaClient
{
    // Ollama's own OLLAMA_HOST setting, so a custom port or address is found too; 0.0.0.0 means this PC.
    // Must stay above Http: static fields run top to bottom, and below it Http was built with no address, so no Ollama model was ever found.
    internal static Uri Address { get; } = Resolve(Environment.GetEnvironmentVariable("OLLAMA_HOST"));

    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        BaseAddress = Address, Timeout = Timeout.InfiniteTimeSpan
    };

    internal static Uri Resolve(string? host)
    {
        host = host?.Trim();
        if (string.IsNullOrEmpty(host)) return new Uri("http://127.0.0.1:11434/");
        if (!host.Contains("://")) host = "http://" + host;
        if (!Uri.TryCreate(host, UriKind.Absolute, out var uri)) return new Uri("http://127.0.0.1:11434/");
        var name = uri.Host is "0.0.0.0" or "::" or "[::]" ? "127.0.0.1" : uri.Host;
        var port = uri.IsDefaultPort && !host.Contains($":{uri.Port}") ? 11434 : uri.Port;
        return new Uri($"{uri.Scheme}://{name}:{port}/");
    }

    // Installed but not running (no tray app at sign-in): start the server for a run that needs it, never just to list models.
    // It joins AgentDeck's job, so it ends with AgentDeck instead of idling in the background afterwards.
    private static readonly SemaphoreSlim Starting = new(1, 1);
    private static DateTime lastStartTry;
    private static string UsedMarker => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "ollama-used");

    /// <summary>True once AgentDeck has run or downloaded an Ollama model on this PC; only then may the model list start the server.</summary>
    internal static bool UsedBefore => File.Exists(UsedMarker);

    private static async Task<bool> UpAsync(CancellationToken ct)
    {
        using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
        quick.CancelAfter(TimeSpan.FromSeconds(2));
        try { using var r = await Http.GetAsync("api/version", quick.Token); return r.IsSuccessStatusCode; }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
    }

    /// <summary>Starts `ollama serve` when it is installed and not answering. Called by a local run or download, so the user asked for it.</summary>
    internal static async Task EnsureRunningAsync(CancellationToken ct)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(UsedMarker)!); if (!File.Exists(UsedMarker)) File.WriteAllText(UsedMarker, ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (await UpAsync(ct) || ToolPath.Find("ollama") is not { } exe) return;
        await Starting.WaitAsync(ct);
        try
        {
            if (await UpAsync(ct) || DateTime.UtcNow - lastStartTry < TimeSpan.FromMinutes(1)) return; // one start attempt a minute, not one per call
            lastStartTry = DateTime.UtcNow;
            try { ProcessJob.Add(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "serve") { CreateNoWindow = true, UseShellExecute = false })); }
            catch (System.ComponentModel.Win32Exception) { return; }
            for (var i = 0; i < 20 && !await UpAsync(ct); i++) await Task.Delay(500, ct);
        }
        finally { Starting.Release(); }
    }

    // Desktop and stdio MCP share a single local inference slot. Independent Ollama clients have their own limits.
    private static string? residentRuntime; // which runtime may still hold a model in GPU memory

    /// <summary>One local generation at a time, and one runtime's model in memory: switching between Ollama and a local server
    /// unloads the other first, so two big models never share 12-16 GB of VRAM.</summary>
    internal static async Task<FileStream> AcquireInferenceSlotAsync(CancellationToken ct, string runtime = "ollama")
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck");
        Directory.CreateDirectory(folder);
        var slot = await LocalLease.AcquireAsync(Path.Combine(folder, "ollama-inference.lock"), ct);
        if (residentRuntime != runtime) await (runtime == "ollama" ? LocalServers.UnloadAsync() : UnloadAllAsync());
        residentRuntime = runtime;
        return slot;
    }

    /// <summary>Frees the GPU from both chat runtimes before another program (ComfyUI) needs it; the next chat call loads its model again.</summary>
    internal static async Task ReleaseGpuAsync()
    {
        await Task.WhenAll(UnloadAllAsync(), LocalServers.UnloadAsync());
        residentRuntime = null;
    }

    /// <summary>Asks Ollama to drop every loaded model now (keep_alive 0). Ollama not running means nothing to free.</summary>
    internal static async Task UnloadAllAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var loaded = await Http.GetFromJsonAsync<JsonElement>("api/ps", timeout.Token);
            foreach (var name in loaded.Get("models").Items().Select(m => m.Str("name")).OfType<string>())
                (await Http.PostAsJsonAsync("api/generate", new { model = name, keep_alive = 0 }, timeout.Token)).Dispose();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException or NotSupportedException) { }
    }

    internal static async Task PullAsync(string model, Action<string> report, CancellationToken ct, HttpClient? client = null)
    {
        if (client is null) await EnsureRunningAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/pull") { Content = JsonContent.Create(new { model, stream = true }) };
        using var response = await (client ?? Http).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Ollama download returned {(int)response.StatusCode}. Start Ollama, check the model's access requirements, and retry.");
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Trim().Length == 0) continue;
            using var json = JsonDocument.Parse(line); var item = json.RootElement;
            if (item.Str("error") is { } error) throw new InvalidOperationException(TextSafety.Clean(error));
            var status = item.Str("status") ?? "Downloading…";
            var total = item.Get("total"); var completed = item.Get("completed");
            if (total.ValueKind == JsonValueKind.Number && total.TryGetInt64(out var bytes) && bytes > 0 && completed.ValueKind == JsonValueKind.Number && completed.TryGetInt64(out var done)) status += $" · {Math.Clamp(done * 100d / bytes, 0, 100):0}% · {done / 1073741824d:0.0}/{bytes / 1073741824d:0.0} GiB";
            report(status);
            if (item.Str("status") == "success") return;
        }
        throw new InvalidOperationException("Ollama's download stream ended without confirming success. Retry to resume cached layers.");
    }
    internal static async Task DeleteAsync(string model, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "api/delete") { Content = JsonContent.Create(new { model }) };
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }
    internal static async Task<string> PrepareHermesModelAsync(string model, CancellationToken ct)
    {
        using var response = await Http.PostAsJsonAsync("api/show", new { model }, ct); response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var context = data.Get("model_info").ValueKind == JsonValueKind.Object ? data.Get("model_info").EnumerateObject().Where(p => p.Name.EndsWith(".context_length", StringComparison.Ordinal)).Select(p => p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var n) ? n : 0).DefaultIfEmpty().Max() : 0;
        if (context < 64000) throw new InvalidOperationException("This model does not advertise Hermes' required 64K context capacity. Choose a compatible model.");
        var alias = "agentdeck-hermes-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(model))).ToLowerInvariant()[..16] + ":64k";
        using var created = await Http.PostAsJsonAsync("api/create", new { model = alias, from = model, parameters = new { num_ctx = 64000 }, stream = false }, ct);
        created.EnsureSuccessStatusCode();
        var result = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (result.Str("status") != "success") throw new InvalidOperationException("Ollama did not confirm the isolated Hermes model configuration: " + TextSafety.Clean(result.Str("error") ?? "unknown result"));
        return alias;
    }
    internal static async Task VerifyHermesContextAsync(string model, CancellationToken ct)
    {
        var state = await Http.GetFromJsonAsync<JsonElement>("api/ps", ct);
        var served = state.Get("models").Items().FirstOrDefault(m => m.Str("name") == model || m.Str("model") == model).Int("context_length");
        if (served is null or < 64000) throw new InvalidOperationException("Ollama did not report the required live 64K Hermes context. The response was not accepted as verified execution.");
    }

    public static async Task<LocalModel[]> DiscoverAsync(CancellationToken ct)
    {
        JsonElement list;
        try { list = await Http.GetFromJsonAsync<JsonElement>("api/tags", ct); }
        catch (HttpRequestException) when (UsedBefore)
        {
            await EnsureRunningAsync(ct);
            list = await Http.GetFromJsonAsync<JsonElement>("api/tags", ct);
        }
        var loaded = new HashSet<string>();
        try { foreach (var item in (await Http.GetFromJsonAsync<JsonElement>("api/ps", ct)).Get("models").Items()) if (item.Str("name") is { } n) loaded.Add(n); }
        catch (HttpRequestException) { }
        var result = new List<LocalModel>();
        foreach (var model in list.Get("models").Items())
        {
            if (model.Str("name") is not string name || name.StartsWith("agentdeck-hermes-", StringComparison.Ordinal) || name.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase) || model.Str("remote_model") is { Length: > 0 })
                continue;
            using var response = await Http.PostAsJsonAsync("api/show", new { model = name }, ct);
            if (!response.IsSuccessStatusCode)
                continue;
            var metadata = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (metadata.Str("remote_model") is { Length: > 0 } || metadata.Str("remote_host") is { Length: > 0 })
                continue;
            var capabilities = Capabilities(metadata);
            var info = metadata.Get("model_info");
            var context = info.ValueKind == JsonValueKind.Object ? info.EnumerateObject().Where(p => p.Name.EndsWith(".context_length", StringComparison.Ordinal)).Select(p => p.Value.TryGetInt32(out var size) ? size : 0).DefaultIfEmpty(0).Max() : 0;
            var number = System.Text.RegularExpressions.Regex.Match(metadata.Get("details").Str("parameter_size") ?? "", @"([\d.]+)\s*([BM])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var parameters = number.Success && double.TryParse(number.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var count) ? count / (number.Groups[2].Value.Equals("M", StringComparison.OrdinalIgnoreCase) ? 1000 : 1) : 0;
            result.Add(new LocalModel(name, capabilities, metadata.Get("details").Str("family"), Bytes: model.Get("size") is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var bytes) ? bytes : 0, Parameters: parameters, ContextTokens: context, Loaded: loaded.Contains(name)));
        }
        return result.ToArray();
    }

    internal static string[] Capabilities(JsonElement metadata)
    {
        var capabilities = metadata.Get("capabilities").Items().Select(x => x.GetString()).OfType<string>();
        // Raw custom templates omit tool definitions and tool-call framing even when GGUF metadata advertises tools.
        if (System.Text.RegularExpressions.Regex.IsMatch(metadata.Str("template") ?? "", @"^\s*\{\{\s*\.Prompt\s*\}\}\s*$")) capabilities = capabilities.Where(c => c != "tools");
        return capabilities.ToArray();
    }

    // Ollama drops an idle model after 5 minutes, and reloading the 8B chat model took 29 s of every reply after a pause.
    // ReleaseGpuAsync still frees the card at once when an image or video job needs it.
    internal const string KeepAlive = "30m";

    /// <summary>One non-streaming chat turn with tool definitions. Returns the assistant message.</summary>
    public static async Task<(JsonElement Message, int? Input, int? Output)> ChatAsync(LocalModel model, IEnumerable<object> messages,
        object[] tools, CancellationToken ct)
    {
        var content = messages.ToArray();
        using var remote = ComputeDevices.Client(model);
        if (remote is null) await EnsureRunningAsync(ct);
        using var slot = model.Source == "local" ? await AcquireInferenceSlotAsync(ct) : null;
        using var response = await (remote ?? Http).PostAsJsonAsync("api/chat", new
        {
            model = model.Name, stream = false, keep_alive = KeepAlive, think = model.CanDisableThinking ? (bool?)false : null, messages = content, tools,
            options = new { temperature = 0.1, num_ctx = Math.Clamp(Math.Max(8192, EstimateTokens(content, tools) + 2048), 2048, model.ContextTokens > 0 ? Math.Clamp(model.ContextTokens, 2048, 65536) : 8192), num_predict = 4096 }
        }, new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }, ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (body.Str("error") is not null || !response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Ollama: {TextSafety.Clean(body.Str("error") ?? response.StatusCode.ToString())}");
        // A step cut off at the output cap may have lost its tool call (a half-written file). Never pass that on as a finished answer.
        if (body.Str("done_reason") == "length")
            throw new InvalidOperationException("The local model reached its output limit before finishing this step. Ask for a smaller change, or split the task.");
        return (body.Get("message").Clone(), body.Int("prompt_eval_count"), body.Int("eval_count"));
    }

    internal static int EstimateTokens(IEnumerable<object> messages, object[] tools)
    {
        // Conservative text estimate plus an image allowance. Base64 bytes are not text-context tokens.
        var serialized = JsonSerializer.SerializeToElement(messages);
        return JsonSerializer.Serialize(tools).Length / 4 + serialized.EnumerateArray().Sum(m =>
            ((m.Str("content")?.Length ?? 0) + (m.Get("tool_calls").ValueKind == JsonValueKind.Array ? m.Get("tool_calls").GetRawText().Length : 0)) / 4
            + m.Get("images").Items().Count() * 2048 + 16);
    }

    public static async Task<AgentResult> RunAsync(LocalModel model, string prompt, Attachment[] images,
        Action<string> delta, CancellationToken ct, object? schema = null, bool includeLocalSkills = true)
    {
        if (!model.Completion || (images.Length > 0 && !model.Vision))
            throw new InvalidOperationException($"{model.Name} does not report the required capabilities.");
        if (includeLocalSkills) prompt = LocalSkills.Augment(prompt);
        var encoded = new List<string>();
        foreach (var image in images)
            encoded.Add(Convert.ToBase64String(await File.ReadAllBytesAsync(image.Path, ct)));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(new
            {
                model = model.Name, stream = true, keep_alive = KeepAlive, format = schema, think = model.CanDisableThinking ? (bool?)false : null, messages = new[] { new { role = "user", content = prompt, images = encoded } },
                options = new { temperature = 0.2, num_ctx = Math.Clamp(Math.Max(8192, (prompt.Length + 3) / 4 + 2048), 2048, model.ContextTokens > 0 ? Math.Clamp(model.ContextTokens, 2048, 65536) : 8192), num_predict = 4096 }
            }, options: new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull })
        };
        using var remote = ComputeDevices.Client(model);
        if (remote is null) await EnsureRunningAsync(ct);
        using var slot = model.Source == "local" ? await AcquireInferenceSlotAsync(ct) : null;
        using var response = await (remote ?? Http).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var text = new StringBuilder();
        while (await reader.ReadLineAsync(ct) is string line)
        {
            using var doc = JsonDocument.Parse(line);
            var message = doc.RootElement;
            if (message.Str("error") is string error)
                throw new InvalidOperationException(TextSafety.Clean(error));
            if (message.Get("message").Str("content") is string chunk)
            {
                text.Append(chunk);
                if (chunk.Length > 0)
                    delta(chunk);
            }
            if (message.True("done"))
            {
                if (string.IsNullOrWhiteSpace(text.ToString()))
                    throw new InvalidOperationException($"Ollama returned no answer ({message.Str("done_reason") ?? "no reason reported"}). Try a different local model.");
                if (message.Str("done_reason") == "length")
                {
                    if (schema is not null) throw new InvalidOperationException("The local model reached its output limit before finishing its structured reply. Try a smaller request or a different local model.");
                    const string cut = "\n\n[The local model reached its length limit, so this answer stops early. Ask it to continue.]";
                    text.Append(cut);
                    delta(cut);
                }
                return new AgentResult(TextSafety.Clean(text.ToString()), message.Int("prompt_eval_count"), message.Int("eval_count"));
            }
        }
        throw new InvalidOperationException("Ollama stream ended before completion.");
    }
}
