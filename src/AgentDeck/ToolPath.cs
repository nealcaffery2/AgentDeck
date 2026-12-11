using System.IO;

namespace AgentDeck;

internal static class ToolPath
{
    public static string? Find(string command)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Concat([Path.Combine(user, ".local", "bin"), Path.Combine(local, "Programs", "Ollama"), Path.Combine(local, "Microsoft", "WinGet", "Links"), Path.Combine(local, "hermes", "bin"), Path.Combine(user, ".grok", "bin")]).ToArray();
        foreach (var folder in folders)
        {
            var path = Path.Combine(folder.Trim('"'), command + ".exe");
            if (Path.IsPathFullyQualified(path) && File.Exists(path))
                return path;
        }
        // An npm install (npm i -g @anthropic-ai/claude-code) leaves only a .cmd shim on PATH. Starting a .cmd with arguments goes
        // through cmd.exe and its quoting rules, so use the real .exe the shim points at instead.
        foreach (var folder in folders)
        {
            var root = folder.Trim('"');
            var shim = Path.Combine(root, command + ".cmd");
            if (!Path.IsPathFullyQualified(shim) || !File.Exists(shim)) continue;
            var target = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(shim), @"""%dp0%\\([^""%]+\.exe)""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!target.Success) continue;
            var path = Path.GetFullPath(Path.Combine(root, target.Groups[1].Value));
            if (path.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(path)) return path;
        }
        // Gemini CLI's npm package has no .exe for the shim to point at. Callers must pass prompts on stdin, never as arguments: cmd.exe re-parses < and >.
        if (command is "gemini" or "grok")
            foreach (var folder in folders)
                if (Path.Combine(folder.Trim('"'), command + ".cmd") is var shim && Path.IsPathFullyQualified(shim) && File.Exists(shim)) return shim;
        var openAi = Path.Combine(local, "OpenAI", "Codex", "bin");
        if (command == "codex")
            return (Directory.Exists(openAi) ? Directory.EnumerateDirectories(openAi).OrderByDescending(Directory.GetLastWriteTimeUtc)
                .Select(x => Path.Combine(x, "codex.exe")).FirstOrDefault(File.Exists) : null) ?? NpmCodex(folders);
        return null;
    }

    // npm i -g @openai/codex: the shim runs codex.js, which starts the native codex.exe shipped in the package's vendor folder.
    private static string? NpmCodex(string[] folders)
    {
        foreach (var folder in folders)
        {
            var package = Path.Combine(folder.Trim('"'), "node_modules", "@openai");
            if (!Path.IsPathFullyQualified(package) || !Directory.Exists(package)) continue;
            var exe = Directory.EnumerateFiles(package, "codex.exe", SearchOption.AllDirectories).FirstOrDefault(p => p.Contains(Path.DirectorySeparatorChar + "vendor" + Path.DirectorySeparatorChar));
            if (exe is not null) return exe;
        }
        return null;
    }
}
