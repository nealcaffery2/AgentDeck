using System.IO;

namespace AgentDeck;

internal static class ToolPath
{
    public static string? Find(string command)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Concat([Path.Combine(user, ".local", "bin"), Path.Combine(local, "Programs", "Ollama"), Path.Combine(local, "Microsoft", "WinGet", "Links")]);
        foreach (var folder in folders)
        {
            var path = Path.Combine(folder.Trim('"'), command + ".exe");
            if (Path.IsPathFullyQualified(path) && File.Exists(path))
                return path;
        }
        var openAi = Path.Combine(local, "OpenAI", "Codex", "bin");
        if (command == "codex" && Directory.Exists(openAi))
            return Directory.EnumerateDirectories(openAi).OrderByDescending(Directory.GetLastWriteTimeUtc)
                .Select(x => Path.Combine(x, "codex.exe")).FirstOrDefault(File.Exists);
        return null;
    }
}
