using System.IO;
using System.Text.RegularExpressions;

namespace AgentDeck;

internal static class ProjectFiles
{
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".log", ".json", ".xml", ".cs", ".cpp", ".h", ".psc", ".ini", ".yaml", ".yml", ".toml", ".csv",
          ".csproj", ".sln", ".xaml", ".py", ".js", ".ts", ".css", ".html" };

    public static string VerifyTextFile(string root, string file)
    {
        var project = Path.GetFullPath(root);
        var full = Path.GetFullPath(file);
        var relative = Path.GetRelativePath(project, full);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relative) || relative.Contains(':') || !CapabilityRegistry.SafePath(full))
            throw new UnauthorizedAccessException("The file must be inside the selected project and use a direct path.");
        var names = relative.Split(Path.DirectorySeparatorChar);
        if (names.Any(name => name.StartsWith('.') || name.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("secret", StringComparison.OrdinalIgnoreCase)) || !TextExtensions.Contains(Path.GetExtension(full)))
            throw new UnauthorizedAccessException("Choose a supported source or text file outside private configuration directories.");
        var info = new FileInfo(full);
        if (!info.Exists || info.Length > 20000)
            throw new InvalidOperationException("Choose an existing text file under 20 KB.");
        var text = File.ReadAllText(full);
        if (text.Contains('\0') || TextSafety.Clean(text) != text)
            throw new UnauthorizedAccessException("This file appears to contain binary data or credentials.");
        return full;
    }
}

internal static partial class GitWorkspace
{
    public static async Task<string[]> BranchesAsync(string project, CancellationToken ct)
    {
        await VerifyRoot(project, ct);
        var lines = await RunAsync(project, ["for-each-ref", "--format=%(refname:short)", "refs/heads"], ct);
        return lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static async Task<string> CreateAsync(string project, string branch, string storage, CancellationToken ct)
    {
        await VerifyRoot(project, ct);
        if (!(await BranchesAsync(project, ct)).Contains(branch, StringComparer.Ordinal))
            throw new InvalidOperationException("Select an existing local branch.");
        var id = Guid.NewGuid().ToString("N");
        var worktree = Path.Combine(storage, id);
        var reference = (await RunAsync(project, ["rev-parse", "--verify", "refs/heads/" + branch + "^{commit}"], ct)).Trim();
        if (!ObjectId().IsMatch(reference))
            throw new InvalidOperationException("Git did not resolve the selected branch.");
        Directory.CreateDirectory(storage);
        if (!CapabilityRegistry.SafePath(storage))
            throw new UnauthorizedAccessException("The worktree storage directory must use a direct path.");
        // An empty hooks directory suppresses repo and user hooks for this operation.
        var noHooks = Path.Combine(storage, "disabled-hooks");
        Directory.CreateDirectory(noHooks);
        if (!CapabilityRegistry.SafePath(noHooks) || Directory.EnumerateFileSystemEntries(noHooks).Any())
            throw new UnauthorizedAccessException("The Git hooks override directory must be empty and use a direct path.");
        await RunAsync(project, ["-c", "core.hooksPath=" + noHooks, "worktree", "add", "-b", $"agentdeck/{id}", worktree, reference], ct);
        return worktree;
    }

    public static async Task<string> ReviewAsync(string project, CancellationToken ct)
    {
        await VerifyRoot(project, ct);
        var status = await RunAsync(project, ["--no-optional-locks", "status", "--short", "--branch"], ct);
        var commit = await RunAsync(project, ["log", "-1", "--format=%h %s"], ct);
        var staged = await RunAsync(project, ["--no-pager", "diff", "--cached", "--no-ext-diff", "--no-textconv"], ct);
        var diff = await RunAsync(project, ["--no-pager", "diff", "--no-ext-diff", "--no-textconv"], ct);
        return $"Status\n{status}\nLatest commit\n{commit}\nStaged diff\n{staged}\nWorking diff\n{diff}";
    }

    private static async Task VerifyRoot(string project, CancellationToken ct)
    {
        if (!Directory.Exists(project) || !CapabilityRegistry.SafePath(project))
            throw new UnauthorizedAccessException("The selected project directory must exist and use a direct path.");
        var root = (await RunAsync(project, ["rev-parse", "--show-toplevel"], ct)).Trim();
        if (!string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(project)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Select the root of the Git repository to use Git workspace controls.");
    }

    private static async Task<string> RunAsync(string cwd, string[] args, CancellationToken ct)
    {
        using var process = new ProviderProcess("git", cwd, ["-c", "core.fsmonitor=false", "-c", "gc.auto=0", ..args]);
        var output = await process.ReadAllAsync(ct);
        if (await process.ExitAsync(ct) != 0)
            throw await process.FailureAsync("Git", ct);
        const int maximum = 150000;
        return TextSafety.Clean(output.Length <= maximum ? output : output[..maximum] + "\n[output truncated]");
    }

    [GeneratedRegex("^[a-f0-9]{40}([a-f0-9]{24})?$")]
    private static partial Regex ObjectId();
}
