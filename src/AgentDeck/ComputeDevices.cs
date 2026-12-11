using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AgentDeck;

internal sealed record ComputeNode(string Id, string Name, string Url, string ProtectedKey, bool On = true);
internal sealed record ComputeShare(bool On = false, string[]? Models = null, int ContextTokens = 16384, bool Browser = false, bool Computer = false);
internal sealed record ComputeManifest(int Protocol, string Device, double RamGb, double AvailableRamGb, bool Busy, int ContextTokens, bool Browser, bool Computer, LocalModel[] Models);
internal sealed record ComputeProbe(ComputeNode Node, ComputeManifest? Manifest, string Status, double LatencyMs);

internal static class ComputeDevices
{
    private static IReadOnlyDictionary<string, ComputeNode> nodes = new Dictionary<string, ComputeNode>();
    private static readonly SocketsHttpHandler Handler = new() { UseProxy = false, AllowAutoRedirect = false };
    public static void Configure(IEnumerable<ComputeNode> saved) => nodes = saved.Where(n => n.On).ToDictionary(n => n.Id);
    public static Uri Endpoint(string value)
    {
        if (!Uri.TryCreate(value.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            !(uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback))
            throw new InvalidOperationException("Use a private HTTPS device URL, or an HTTP loopback tunnel. Credentials belong in the pairing-key field.");
        return uri;
    }
    internal static HttpClient Client(ComputeNode node)
    {
        var client = new HttpClient(Handler, disposeHandler: false) { BaseAddress = Endpoint(node.Url), Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Connectors.Unprotect(node.ProtectedKey));
        return client;
    }
    internal static HttpClient? Client(LocalModel model) => model.Source == "local" ? null
        : nodes.TryGetValue(model.Source, out var node) ? Client(node) : throw new InvalidOperationException($"Compute device {model.Device} is disabled or no longer paired. Refresh devices.");

    public static async Task<ComputeProbe> ProbeAsync(ComputeNode node, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var client = Client(node);
            using var response = await client.GetAsync("agentdeck/node", ct);
            if (!response.IsSuccessStatusCode) return new(node, null, response.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "Pairing key rejected or revoked" : $"Device refused ({(int)response.StatusCode}); use its Tailscale Serve URL", clock.Elapsed.TotalMilliseconds);
            var manifest = await response.Content.ReadFromJsonAsync<ComputeManifest>(ct) ?? throw new InvalidOperationException("No device manifest returned.");
            if (manifest is not { Protocol: 1, Models: { Length: <= 128 }, ContextTokens: >= 2048 and <= 65536 } || manifest.RamGb < 0 || manifest.AvailableRamGb < 0 ||
                manifest.Models.Any(m => m is null || string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 180 || m.Name.Any(char.IsControl) || m.Capabilities is not { Length: <= 32 } || m.Bytes < 0 || m.ContextTokens < 0))
                throw new InvalidOperationException("Unsupported or invalid device inventory.");
            return new(node, manifest, manifest.Busy ? "Busy" : $"Ready · {manifest.Models.Length} models", clock.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or FormatException or System.Security.Cryptography.CryptographicException)
        { return new(node, null, ex is OperationCanceledException ? "Offline or timed out" : TextSafety.Clean(ex.Message)[..Math.Min(160, TextSafety.Clean(ex.Message).Length)], clock.Elapsed.TotalMilliseconds); }
    }
    public static LocalModel[] Models(IEnumerable<ComputeProbe> probes) => probes.Where(p => p.Manifest is { Busy: false }).SelectMany(p => p.Manifest!.Models
        .Where(m => m.Loaded || m.Bytes == 0 || m.Bytes / 1073741824d + 1.5 <= p.Manifest.AvailableRamGb * 0.8)
        .Select(m => m with { Source = p.Node.Id, Device = p.Node.Name, ContextTokens = Math.Min(m.ContextTokens == 0 ? p.Manifest.ContextTokens : m.ContextTokens, p.Manifest.ContextTokens), LatencyMs = p.LatencyMs })).ToArray();
}
