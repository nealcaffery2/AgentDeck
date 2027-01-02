using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Only loopback is bound. Tailscale Serve supplies TLS, private connectivity and identity headers.
// The pairing key is an additional grant, independent of tailnet membership. No arbitrary proxy URLs.
internal sealed class ComputeHost : IDisposable
{
    public const int Port = 47822;
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim slot = new(1);
    private readonly ComputeShare policy;
    private readonly byte[][] keyHashes;
    private readonly bool requireIdentity;
    private readonly HttpClient backend;
    private readonly Func<CancellationToken, Task<LocalModel[]>> inventory;
    private readonly Func<CancellationToken, Task<IDisposable?>> lease;
    internal Func<string, JsonObject, CancellationToken, Task<string>>? Tools { get; init; }
    private int busy;
    public static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public ComputeHost(ComputeShare policy, string key, int port = Port, bool requireIdentity = true, HttpMessageHandler? handler = null, Func<CancellationToken, Task<LocalModel[]>>? inventory = null, Func<CancellationToken, Task<IDisposable?>>? lease = null, IEnumerable<string>? grants = null)
    {
        if (!policy.On || key.Length < 32 || policy.Models is not { Length: > 0 }) throw new InvalidOperationException("Enable sharing and choose at least one model before starting the device host.");
        this.policy = policy; this.requireIdentity = requireIdentity;
        // The owner's pairing key plus one key per approved borrow request, each revocable on its own.
        keyHashes = [SHA256.HashData(Encoding.UTF8.GetBytes(key)), .. (grants ?? []).Where(g => g.Length >= 32).Select(g => SHA256.HashData(Encoding.UTF8.GetBytes(g)))];
        backend = handler is null ? new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) : new HttpClient(handler, false);
        backend.BaseAddress = OllamaClient.Address; backend.Timeout = Timeout.InfiniteTimeSpan;
        this.inventory = inventory ?? OllamaClient.DiscoverAsync;
        this.lease = lease ?? (async ct => await OllamaClient.AcquireInferenceSlotAsync(ct));
        listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        _ = ListenAsync();
    }
    private async Task ListenAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext request;
            try { request = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }
            _ = ServeAsync(request);
        }
    }
    internal bool Authenticated(string? authorization) => authorization is { } header && header.StartsWith("Bearer ", StringComparison.Ordinal)
        && SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])) is var given && keyHashes.Aggregate(false, (hit, hash) => CryptographicOperations.FixedTimeEquals(hash, given) | hit);
    private static async Task<JsonObject> Body(HttpListenerRequest request, CancellationToken ct)
    {
        const int max = 36 * 1024 * 1024;
        if (request.ContentLength64 > max) throw new InvalidOperationException("Request exceeds the device's size limit.");
        using var buffer = new MemoryStream(); var bytes = new byte[16384]; int count;
        while ((count = await request.InputStream.ReadAsync(bytes, ct)) > 0)
        {
            if (buffer.Length + count > max) throw new InvalidOperationException("Request exceeds the device's size limit.");
            buffer.Write(bytes, 0, count);
        }
        return JsonNode.Parse(buffer.ToArray())?.AsObject() ?? throw new InvalidOperationException("A JSON object is required.");
    }
    private async Task ServeAsync(HttpListenerContext context)
    {
        var (request, response) = (context.Request, context.Response);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var ct = timeout.Token;
        try
        {
            response.Headers["Cache-Control"] = "no-store";
            if (!Authenticated(request.Headers["Authorization"])) { response.StatusCode = 401; return; }
            if (request.Headers["Origin"] is not null || requireIdentity && string.IsNullOrWhiteSpace(request.Headers["Tailscale-User-Login"])) { response.StatusCode = 403; return; }
            if (request.HttpMethod == "GET" && request.Url?.AbsolutePath == "/agentdeck/node")
            {
                var models = (await inventory(ct)).Where(m => policy.Models!.Contains(m.Name)).Take(128).ToArray();
                var memory = Memory();
                var manifest = new ComputeManifest(1, Environment.MachineName, memory.Total, memory.Available, Volatile.Read(ref busy) != 0, Math.Clamp(policy.ContextTokens, 2048, 65536), policy.Browser && Tools is not null, policy.Computer && Tools is not null, models);
                response.ContentType = "application/json";
                await response.OutputStream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(manifest), ct); return;
            }
            if (request.HttpMethod == "POST" && request.Url?.AbsolutePath == "/agentdeck/tools")
            {
                var body = await Body(request, ct);
                var name = body["name"]?.GetValue<string>() ?? "";
                if (!(new[] { "browser_open", "browser_read", "browser_run_js", "browser_screenshot" }.Contains(name) && policy.Browser || name.StartsWith("computer_", StringComparison.Ordinal) && policy.Computer) || Tools is null) { response.StatusCode = 403; return; }
                if (!await slot.WaitAsync(0, ct)) { response.StatusCode = 503; return; }
                Interlocked.Exchange(ref busy, 1);
                try
                {
                    var arguments = body["arguments"] as JsonObject ?? [];
                    arguments["_peer"] = request.Headers["Tailscale-User-Login"] ?? "Loopback test";
                    arguments["_goal"] = body["goal"]?.GetValue<string>() is { } goal ? goal[..Math.Min(2000, goal.Length)] : "No task description supplied";
                    var output = await Tools(name, arguments, ct);
                    response.ContentType = "application/json"; await response.OutputStream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new { result = output }), ct); return;
                }
                finally { Interlocked.Exchange(ref busy, 0); slot.Release(); }
            }
            if (request.HttpMethod != "POST" || request.Url?.AbsolutePath != "/api/chat") { response.StatusCode = 404; return; }
            var payload = await Body(request, ct);
            Validate(payload, policy);
            if (!await slot.WaitAsync(0, ct)) { response.StatusCode = 503; response.Headers["Retry-After"] = "5"; return; }
            Interlocked.Exchange(ref busy, 1);
            try
            {
                using var acquired = await lease(ct);
                using var upstream = await backend.SendAsync(new HttpRequestMessage(HttpMethod.Post, "api/chat") { Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json") }, HttpCompletionOption.ResponseHeadersRead, ct);
                response.StatusCode = (int)upstream.StatusCode; response.ContentType = upstream.Content.Headers.ContentType?.ToString() ?? "application/x-ndjson";
                await upstream.Content.CopyToAsync(response.OutputStream, ct);
            }
            finally { Interlocked.Exchange(ref busy, 0); slot.Release(); }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or HttpRequestException or IOException or OperationCanceledException or HttpListenerException or ArgumentException or FormatException or OverflowException)
        { try { response.StatusCode = ex is OperationCanceledException ? 504 : 400; } catch (Exception ignored) when (ignored is ObjectDisposedException or InvalidOperationException) { } }
        finally { try { response.Close(); } catch (ObjectDisposedException) { } }
    }
    internal static void Validate(JsonObject payload, ComputeShare policy)
    {
        if (payload["model"]?.GetValue<string>() is not { } model || !policy.Models!.Contains(model)) throw new InvalidOperationException("Model is not shared by this device.");
        if (payload["messages"] is not JsonArray messages || messages.Count is < 1 or > 64) throw new InvalidOperationException("Provide 1 to 64 bounded messages.");
        if (messages.Any(m => (m?["content"]?.ToString().Length ?? 0) > 64000)) throw new InvalidOperationException("A message exceeds the device limit.");
        if (payload["tools"] is JsonArray tools && tools.Count > 32) throw new InvalidOperationException("Too many tools requested.");
        var options = payload["options"] as JsonObject;
        payload["options"] = new JsonObject { ["temperature"] = Math.Clamp(options?["temperature"]?.GetValue<double>() ?? 0.2, 0, 1.5),
            ["num_ctx"] = Math.Clamp(options?["num_ctx"]?.GetValue<int>() ?? 8192, 1024, Math.Clamp(policy.ContextTokens, 2048, 65536)),
            ["num_predict"] = Math.Clamp(options?["num_predict"]?.GetValue<int>() ?? 1536, 16, 8192) };
        payload["keep_alive"] = "2m";
    }
    [StructLayout(LayoutKind.Sequential)] private sealed class MemoryStatus { public uint Length = (uint)Marshal.SizeOf<MemoryStatus>(); public uint Load; public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);
    // CUDA allocations consume Windows commit even when physical RAM is available.
    internal static double? RenderHeadroomGb()
    {
        var state = new MemoryStatus();
        return GlobalMemoryStatusEx(state) ? Math.Min(state.AvailablePhysical, state.AvailablePage) / 1073741824d : null;
    }

    internal static (double Total, double Available) Memory() { var state = new MemoryStatus(); return GlobalMemoryStatusEx(state) ? (state.TotalPhysical / 1073741824d, state.AvailablePhysical / 1073741824d) : (0, 0); }
    /// <summary>What Windows can still promise programs, RAM plus page file. It can run out while RAM still reads as free.</summary>
    internal static double? CommitFreeGb() { var state = new MemoryStatus(); return GlobalMemoryStatusEx(state) ? state.AvailablePage / 1073741824d : null; }
    public void Dispose() { stop.Cancel(); listener.Close(); backend.Dispose(); }
}
