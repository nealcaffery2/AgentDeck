using System.IO;

namespace AgentDeck;

internal enum ProjectSyncMode { Local, SharedFolder, GoogleDrive, Dropbox, GitHub, ComposingPc }

internal sealed record ProjectGitTarget(string LocalBranch, string Remote, string Branch, string FetchUrl, string PushUrl)
{
    public bool IsGitHub => ProjectSync.IsGitHubUrl(FetchUrl) && ProjectSync.IsGitHubUrl(PushUrl);
}

internal static class ProjectSync
{
    internal static string Name(ProjectSyncMode mode) => mode switch
    {
        ProjectSyncMode.SharedFolder => "Shared folder",
        ProjectSyncMode.GoogleDrive => "Google Drive",
        ProjectSyncMode.Dropbox => "Dropbox",
        ProjectSyncMode.GitHub => "GitHub",
        ProjectSyncMode.ComposingPc => "Composing PC",
        _ => "Local folder",
    };

    internal static string Folder(string path)
    {
        path = path.Trim();
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
            throw new InvalidOperationException("Choose an existing project folder.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    internal static bool IsGitHubUrl(string value)
    {
        if (value.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase))
            return value["git@github.com:".Length..].Split('/').Length == 2;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            && uri.Scheme is "https" or "ssh"
            && uri.AbsolutePath.Trim('/').Split('/').Length == 2;
    }
}

internal static partial class GitWorkspace
{
    internal static async Task<ProjectGitTarget> TrackingTargetAsync(string root, CancellationToken ct)
    {
        var branch = await CurrentBranchAsync(root, ct);
        var tracking = (await RunAsync(root, ["for-each-ref", "--format=%(upstream:remotename)%09%(upstream:remoteref)", "refs/heads/" + branch], ct))
            .TrimEnd('\r', '\n').Split('\t');
        const string heads = "refs/heads/";
        if (tracking.Length != 2 || tracking[0].Length == 0 || tracking[0].StartsWith('-') ||
            !tracking[1].StartsWith(heads, StringComparison.Ordinal) || tracking[1].Length <= heads.Length)
            throw new InvalidOperationException("Set an upstream remote branch in Git before syncing.");
        var fetch = (await RunAsync(root, ["remote", "get-url", "--all", tracking[0]], ct)).Trim();
        var push = (await RunAsync(root, ["remote", "get-url", "--push", "--all", tracking[0]], ct)).Trim();
        if (fetch.Contains('\n') || push.Contains('\n'))
            throw new InvalidOperationException("The project remote must have exactly one fetch and push URL.");
        return new ProjectGitTarget(branch, tracking[0], tracking[1][heads.Length..], fetch, push);
    }

    internal static async Task<string> SyncTrackedAsync(string root, ProjectGitTarget expected, bool push, CancellationToken ct)
    {
        if (await TrackingTargetAsync(root, ct) != expected)
            throw new InvalidOperationException("The Git tracking destination changed. Refresh it before syncing.");
        var reference = "refs/heads/" + expected.Branch;
        if (push)
            return await RunAsync(root, ["-c", "push.followTags=false", "push", "--porcelain", "--recurse-submodules=no", expected.Remote, "refs/heads/" + expected.LocalBranch + ":" + reference], ct);
        var status = await RunAsync(root, ["status", "--porcelain"], ct);
        if (!string.IsNullOrWhiteSpace(status))
            throw new InvalidOperationException("Commit or stash your working changes before pulling.");
        return await RunAsync(root, ["pull", "--ff-only", "--no-rebase", "--no-recurse-submodules", expected.Remote, reference], ct);
    }
}
