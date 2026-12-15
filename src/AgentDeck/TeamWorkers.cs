using System.IO;
using System.Text.Json;

namespace AgentDeck;

internal enum MeshJobKind { Text, Code, Review }
internal enum MeshJobState { Queued, Running, Completed, Failed, Declined, Cancelled, Interrupted }

internal sealed record TeamWorkRequest(Guid Id, string From, string To, string Prompt, DateTimeOffset SentAt,
    MeshJobKind Kind = MeshJobKind.Text, string? BaseCommit = null, Guid? ReviewOf = null)
{
    public override string ToString() => $"{Kind} · {(Prompt.Length > 56 ? Prompt[..56] + "…" : Prompt)} · {From} → {To}";
}

internal sealed record MeshEdit(string Path, string Text);

internal sealed record TeamWorkResult(Guid Id, string Worker, string Text, MeshJobState State = MeshJobState.Completed,
    string? Model = null, MeshEdit[]? Edits = null, int? ValidationExit = null);

internal sealed record MeshWorkerOffer(string Machine, string Name, string Model, DateTimeOffset SeenAt,
    string? CodeBase = null, bool Busy = false, Agent? ReviewProvider = null, bool TextReady = true)
{
    public override string ToString() => $"{Name} · {Machine} · {Model}{(CodeBase is null ? "" : " · code")}{(ReviewProvider is null ? "" : $" · {ReviewProvider} review")}{(Busy ? " · busy" : "")}";
}

internal sealed record MeshJob(TeamWorkRequest Request, MeshJobState State, TeamWorkResult? Result);
internal sealed record MeshJobMarker(string Machine, DateTimeOffset At);

internal static class TeamWorkers
{
    internal const int PromptLimit = 12000;
    internal const int CodePromptLimit = 6000;
    internal const int ResultLimit = 12000;
    internal const int EditLimit = 40;
    internal const int BundleLimit = 120000;
    private const int FileLimit = 850000;
    internal static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan RunLifetime = TimeSpan.FromMinutes(21);

    internal static bool IsMachineId(string? id) => id is { Length: 8 } && id.All(Uri.IsHexDigit);
    internal static bool IsCommit(string? commit) => commit is { Length: 40 or 64 } && commit.All(Uri.IsHexDigit);
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal static TeamWorkRequest Send(string folder, string from, string to, string prompt,
        MeshJobKind kind = MeshJobKind.Text, string? baseCommit = null, Guid? reviewOf = null)
    {
        if (!IsMachineId(from) || !IsMachineId(to) || Same(from, to))
            throw new InvalidOperationException("Choose a different worker or enter their eight-character worker ID.");
        prompt = TextSafety.Clean(prompt.Trim());
        var limit = kind == MeshJobKind.Code ? CodePromptLimit : PromptLimit;
        if (prompt.Length == 0 || prompt.Length > limit)
            throw new InvalidOperationException($"Enter a prompt of up to {limit:N0} characters.");
        if (kind == MeshJobKind.Code && !IsCommit(baseCommit))
            throw new InvalidOperationException("Coding jobs need a Git project with a committed checkout.");
        var request = new TeamWorkRequest(Guid.NewGuid(), from.ToLowerInvariant(), to.ToLowerInvariant(), prompt,
            DateTimeOffset.UtcNow, kind, baseCommit, reviewOf);
        var prefix = kind switch { MeshJobKind.Code => "code", MeshJobKind.Review => "review", _ => "request" };
        Write(folder, $"{prefix}-{request.Id:N}.json", request);
        return request;
    }

    internal static TeamWorkRequest[] ReadRequests(string folder, string machine) => Requests(folder)
        .Where(r => Same(r.From, machine) || Same(r.To, machine)).OrderByDescending(r => r.SentAt).Take(75).ToArray();

    internal static MeshJob[] Queue(string folder, string machine) =>
        ReadRequests(folder, machine).Select(request => Status(folder, request, DateTimeOffset.UtcNow)).ToArray();

    private static IEnumerable<TeamWorkRequest> Requests(string folder)
    {
        var dir = WorkerDirectory(folder);
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            var name = Path.GetFileName(file);
            var kind = name.StartsWith("request-", StringComparison.Ordinal) ? MeshJobKind.Text :
                name.StartsWith("code-", StringComparison.Ordinal) ? MeshJobKind.Code :
                name.StartsWith("review-", StringComparison.Ordinal) ? MeshJobKind.Review : (MeshJobKind?)null;
            if (kind is null || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(file)[(name.IndexOf('-') + 1)..], "N", out var id)) continue;
            var request = Read<TeamWorkRequest>(file);
            if (request is { Prompt.Length: > 0 and <= PromptLimit } && request.Id == id && request.Id != Guid.Empty &&
                request.Kind == kind && IsMachineId(request.From) && IsMachineId(request.To) && !Same(request.From, request.To) &&
                (kind != MeshJobKind.Code || request.Prompt.Length <= CodePromptLimit && IsCommit(request.BaseCommit)))
                yield return request;
        }
    }

    internal static MeshWorkerOffer[] Offers(string folder, DateTimeOffset now)
    {
        var dir = WorkerDirectory(folder);
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir, "worker-*.json")
            .Select(file => (file, offer: Read<MeshWorkerOffer>(file)))
            .Where(x => x.offer is { Name.Length: > 0 and <= 80, Model.Length: > 0 and <= 200 } offer &&
                IsMachineId(offer.Machine) && Same(Path.GetFileName(x.file), $"worker-{offer.Machine}.json") &&
                offer.SeenAt <= now.AddMinutes(1) && now - offer.SeenAt <= OfferLifetime)
            .Select(x => x.offer!).OrderBy(x => x.Name).ThenBy(x => x.Machine).ToArray();
    }

    internal static void Advertise(string folder, MeshWorkerOffer record)
    {
        if (!IsMachineId(record.Machine)) throw new InvalidOperationException("Worker ID is invalid.");
        Write(folder, $"worker-{record.Machine}.json", record, replace: true);
    }

    internal static void Withdraw(string folder, string machine)
    {
        if (IsMachineId(machine) && Directory.Exists(WorkerDirectory(folder)))
            Advertise(folder, new MeshWorkerOffer(machine, "Offline", "Offline", DateTimeOffset.UnixEpoch));
    }

    internal static MeshWorkerOffer? ChooseWorker(string folder, string requester, MeshJobKind kind, string? commit, DateTimeOffset now)
    {
        var candidates = Offers(folder, now).Where(offer => !Same(offer.Machine, requester) && (kind switch
        {
            MeshJobKind.Code => commit is not null && offer.CodeBase == commit,
            MeshJobKind.Review => offer.ReviewProvider is Agent.Codex or Agent.Claude,
            _ => offer.TextReady,
        })).ToArray();
        if (candidates.Length == 0) return null;
        var ids = candidates.Select(offer => offer.Machine).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var assigned = Requests(folder).Where(request => ids.Contains(request.To))
            .Where(request => Status(folder, request, now).State is MeshJobState.Queued or MeshJobState.Running)
            .ToLookup(request => request.To, StringComparer.OrdinalIgnoreCase);
        return candidates.OrderBy(offer => assigned[offer.Machine].Count() + (offer.Busy ? 1 : 0))
            .ThenBy(offer => offer.Machine, StringComparer.OrdinalIgnoreCase).First();
    }

    internal static MeshJob Status(string folder, TeamWorkRequest request, DateTimeOffset now)
    {
        var result = Result(folder, request);
        if (IsCancelled(folder, request)) return new MeshJob(request, MeshJobState.Cancelled, null);
        if (result is not null) return new MeshJob(request, result.State, result);
        var started = Read<MeshJobMarker>(Path.Combine(WorkerDirectory(folder), $"running-{request.Id:N}.json"));
        return new MeshJob(request, started is not null && Same(started.Machine, request.To)
            ? now - started.At < RunLifetime ? MeshJobState.Running : MeshJobState.Interrupted : MeshJobState.Queued, null);
    }

    internal static TeamWorkResult? Result(string folder, TeamWorkRequest request)
    {
        var result = Read<TeamWorkResult>(Path.Combine(WorkerDirectory(folder), $"result-{request.Id:N}.json"));
        return result is { Text.Length: > 0 and <= ResultLimit } && result.Id == request.Id && Same(result.Worker, request.To) &&
            result.State is MeshJobState.Completed or MeshJobState.Failed or MeshJobState.Declined &&
            (result.Edits is null || request.Kind == MeshJobKind.Code && ValidEdits(result.Edits)) ? result : null;
    }

    internal static bool ValidEdits(MeshEdit[] edits) => edits.Length <= EditLimit &&
        edits.All(edit => edit is { Path.Length: > 0 and <= 300, Text.Length: <= 100000 }) &&
        edits.Select(edit => edit.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == edits.Length &&
        edits.Sum(edit => (long)edit.Path.Length + edit.Text.Length) <= BundleLimit;

    internal static void Cancel(string folder, TeamWorkRequest request, string machine)
    {
        if (!Same(request.From, machine)) throw new InvalidOperationException("Only the sender can cancel this job.");
        var state = Status(folder, request, DateTimeOffset.UtcNow).State;
        if (state is MeshJobState.Cancelled) return;
        if (state is not (MeshJobState.Queued or MeshJobState.Running or MeshJobState.Interrupted))
            throw new InvalidOperationException("This job has already finished.");
        Write(folder, $"cancel-{request.Id:N}.json", new MeshJobMarker(machine, DateTimeOffset.UtcNow), replace: true);
    }

    internal static bool IsCancelled(string folder, TeamWorkRequest request) =>
        Read<MeshJobMarker>(Path.Combine(WorkerDirectory(folder), $"cancel-{request.Id:N}.json")) is { } marker &&
        Same(marker.Machine, request.From);

    internal static void Start(string folder, TeamWorkRequest request, string machine)
    {
        CheckWorker(request, machine);
        if (Status(folder, request, DateTimeOffset.UtcNow).State != MeshJobState.Queued)
            throw new InvalidOperationException("Only a queued job can start. The sender can retry an interrupted job.");
        // Status already ignored any marker that is there (wrong PC, half-synced), so replace it rather than fail forever.
        Write(folder, $"running-{request.Id:N}.json", new MeshJobMarker(machine, DateTimeOffset.UtcNow), replace: true);
    }

    internal static async Task<AgentResult?> RunAsync(string folder, TeamWorkRequest request, string machine,
        LocalModel model, CancellationToken ct)
    {
        CheckWorker(request, machine);
        if (request.Kind != MeshJobKind.Text) throw new InvalidOperationException("Use the project worktree runner for a coding job.");
        if (Result(folder, request) is not null || IsCancelled(folder, request)) return null;
        var reply = await OllamaClient.RunAsync(model, request.Prompt, [], _ => { }, ct, includeLocalSkills: false);
        ct.ThrowIfCancellationRequested();
        if (IsCancelled(folder, request)) return null;
        Complete(folder, request, machine, reply.Text, model: model.Name);
        return reply;
    }

    internal static void Complete(string folder, TeamWorkRequest request, string machine, string text,
        MeshJobState state = MeshJobState.Completed, string? model = null, MeshEdit[]? edits = null, int? validationExit = null)
    {
        CheckWorker(request, machine);
        if (IsCancelled(folder, request)) return;
        if (edits is not null && (request.Kind != MeshJobKind.Code || !ValidEdits(edits)))
            throw new InvalidOperationException("The proposed edits exceed the shared result limits.");
        text = TextSafety.Clean(text);
        if (string.IsNullOrWhiteSpace(text)) text = "The worker returned no summary.";
        Write(folder, $"result-{request.Id:N}.json", new TeamWorkResult(request.Id, machine,
            text.Length > ResultLimit ? text[..(ResultLimit - 6)] + "\n[cut]" : text, state, model, edits, validationExit), replace: Result(folder, request) is null);
    }

    /// <summary>Deletes job records (requests, results, running and cancel markers) and stray temp files last written before the cutoff.
    /// Worker offers stay: each PC keeps rewriting its own. A job whose result carries code edits is kept until
    /// <paramref name="editsCutoffUtc"/> (default 30 days): importing is recorded only on the requester's PC, so the shared folder cannot
    /// tell an imported result from one still waiting, and a week was short enough to lose edits nobody had opened. Returns how many files went.</summary>
    internal static int Prune(string folder, DateTime cutoffUtc, DateTime? editsCutoffUtc = null)
    {
        var removed = 0;
        var editsCutoff = editsCutoffUtc ?? DateTime.UtcNow.AddDays(-30);
        if (editsCutoff > cutoffUtc) editsCutoff = cutoffUtc;
        try
        {
            var dir = WorkerDirectory(folder);
            if (!Directory.Exists(dir)) return 0;
            var files = new DirectoryInfo(dir).EnumerateFiles().ToList();
            var withEdits = files.Where(f => f.Name.StartsWith("result-", StringComparison.Ordinal) && f.LastWriteTimeUtc < cutoffUtc)
                .Where(f => Read<TeamWorkResult>(f.FullName) is { Edits.Length: > 0 })
                .Select(f => JobId(f.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var name = file.Name;
                var record = name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && new[] { "request-", "code-", "review-", "result-", "running-", "cancel-" }.Any(p => name.StartsWith(p, StringComparison.Ordinal));
                var cutoff = withEdits.Contains(JobId(name)) ? editsCutoff : cutoffUtc; // the request and markers stay with the result
                if (!record || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.LastWriteTimeUtc >= cutoff) continue;
                try { file.Delete(); removed++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return removed;
    }

    private static string JobId(string name) => Path.GetFileNameWithoutExtension(name) is var stem && stem.IndexOf('-') is var dash and >= 0 && dash < stem.Length - 1 ? stem[(dash + 1)..] : "";

    private static void CheckWorker(TeamWorkRequest request, string machine)
    {
        if (!Same(request.To, machine)) throw new InvalidOperationException("This request is addressed to another worker.");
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
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > FileLimit) return null;
            using var input = info.OpenRead();
            var buffer = new byte[info.Length + 1];
            var count = input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return count < buffer.Length ? JsonSerializer.Deserialize<T>(buffer.AsSpan(0, count)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static void Write<T>(string folder, string filename, T item, bool replace = false)
    {
        var dir = WorkerDirectory(folder);
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, item);
                if (file.Length > FileLimit) throw new InvalidOperationException("The shared record is too large.");
            }
            File.Move(temp, Path.Combine(dir, filename), replace);
        }
        finally { File.Delete(temp); }
    }
}
