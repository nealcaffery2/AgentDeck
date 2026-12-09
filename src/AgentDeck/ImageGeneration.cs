using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AgentDeck;

internal sealed record ImageProvider(bool On = false, string Url = "", string Model = "", string ProtectedKey = "");
internal static class ImageGeneration
{
    public static async Task<string> GenerateAsync(ImageProvider provider, string prompt, string folder, CancellationToken ct, HttpMessageHandler? handler = null)
    {
        if (!provider.On || provider.Model.Length == 0) throw new InvalidOperationException("Configure and enable an image provider in Settings first.");
        if (prompt.Trim().Length is < 1 or > 12000) throw new InvalidOperationException("Image prompts must contain 1 to 12,000 characters.");
        using var client = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }, handler is null) { BaseAddress = ComputeDevices.Endpoint(provider.Url), Timeout = TimeSpan.FromMinutes(4) };
        if (provider.ProtectedKey.Length > 0) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Connectors.Unprotect(provider.ProtectedKey));
        using var request = new HttpRequestMessage(HttpMethod.Post, "images/generations") { Content = JsonContent.Create(new { model = provider.Model, prompt, n = 1, response_format = "b64_json" }) };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Image provider returned {(int)response.StatusCode}. Check the endpoint, model and account.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(); var bytes = new byte[16384]; int count;
        while ((count = await stream.ReadAsync(bytes, ct)) > 0)
        {
            if (buffer.Length + count > 28 * 1024 * 1024) throw new InvalidOperationException("Generated image exceeds the 20 MB limit.");
            buffer.Write(bytes, 0, count);
        }
        using var json = JsonDocument.Parse(buffer.ToArray());
        var encoded = json.RootElement.Get("data").Items().FirstOrDefault().Str("b64_json") ?? throw new InvalidOperationException("The image provider must return base64 image data.");
        var png = Convert.FromBase64String(encoded);
        if (png.Length > 20 * 1024 * 1024 || png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidOperationException("The provider did not return a supported PNG image.");
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(path, png, ct); return path;
    }
}
