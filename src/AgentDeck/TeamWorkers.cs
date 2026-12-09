using System.IO;
using System.Text.Json;

namespace AgentDeck;

internal sealed record TeamWorkRequest(Guid Id, string From, string To, string Prompt, DateTimeOffset SentAt)
{
    public override string ToString() => $"{(Prompt.Length > 64 ? Prompt[..64] + "…" : Prompt)} · {From} → {To}";
}

internal sealed record TeamWorkResult(Guid Id, string Worker, string Text);

internal static class TeamWorkers
{
    internal const int PromptLimit = 12000;
    internal const int ResultLimit = 12000;
    private const int FileLimit = 80000;

    internal static bool IsMachineId(string? id) => id is { Length: 8 } && id.All(Uri.IsHexDigit);

    internal static TeamWorkRequest Send(string folder, string from, string to, string prompt)
    {
        if (!IsMachineId(from) || !IsMachineId(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Enter your teammate's eight-character worker ID.");
        prompt = prompt.Trim();
        if (prompt.Length is 0 or > PromptLimit)
            throw new InvalidOperationException($"Enter a prompt of up to {PromptLimit:N0} characters.");
        var request = new TeamWorkRequest(Guid.NewGuid(), from, to.ToLowerInvariant(), prompt, DateTimeOffset.UtcNow);
        Write(folder, $"request-{request.Id:N}.json", request);
        return request;
    }

    internal static TeamWorkRequest[] ReadRequests(string folder, string machine)
    {
        var dir = WorkerDirectory(folder);
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, "request-*.json")
            .Select(Read<TeamWorkRequest>)
            .Where(request => request is { Prompt.Length: > 0 and <= PromptLimit } &&
                request.Id != Guid.Empty && IsMachineId(request.From) && IsMachineId(request.To) &&
                (request.From == machine || request.To == machine))
            .OfType<TeamWorkRequest>()
            .DistinctBy(request => request.Id)
            .OrderByDescending(request => request.SentAt)
            .Take(50)
            .ToArray();
    }

    internal static TeamWorkResult? Result(string folder, TeamWorkRequest request)
    {
        var result = Read<TeamWorkResult>(Path.Combine(WorkerDirectory(folder), $"result-{request.Id:N}.json"));
        return result is { Text.Length: > 0 and <= ResultLimit } &&
            result.Id == request.Id && result.Worker == request.To ? result : null;
    }

    internal static async Task<AgentResult?> RunAsync(string folder, TeamWorkRequest request, string machine,
        LocalModel model, CancellationToken ct)
    {
        if (request.To != machine)
            throw new InvalidOperationException("This request is addressed to another worker.");
        if (Result(folder, request) is not null) return null;
        var reply = await OllamaClient.RunAsync(model, request.Prompt, [], _ => { }, ct, includeLocalSkills: false);
        ct.ThrowIfCancellationRequested();
        Complete(folder, request, machine, reply.Text);
        return reply;
    }

    internal static void Complete(string folder, TeamWorkRequest request, string machine, string text)
    {
        if (request.To != machine)
            throw new InvalidOperationException("This request is addressed to another worker.");
        Write(folder, $"result-{request.Id:N}.json", new TeamWorkResult(request.Id, machine,
            text.Length > ResultLimit ? text[..(ResultLimit - 6)] + "\n[cut]" : text));
    }

    private static string WorkerDirectory(string folder)
    {
        var dir = Path.Combine(folder, "agentdeck-workers");
        if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The team worker directory is a link.");
        return dir;
    }

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > FileLimit)
                return null;
            using var input = info.OpenRead();
            var buffer = new byte[FileLimit + 1];
            var count = input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return count <= FileLimit ? JsonSerializer.Deserialize<T>(buffer.AsSpan(0, count)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static void Write<T>(string folder, string filename, T item)
    {
        var dir = WorkerDirectory(folder);
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, item);
            File.Move(temp, Path.Combine(dir, filename));
        }
        finally { File.Delete(temp); }
    }
}
