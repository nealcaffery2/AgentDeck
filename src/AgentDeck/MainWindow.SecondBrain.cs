using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Every user gets a second brain by default: an Obsidian vault that is also AgentDeck's Library,
// with Obsidian installed and the vault registered so it opens straight to it.
public partial class MainWindow
{
    internal async Task SetUpSecondBrainAsync()
    {
        try
        {
            var vault = settings.LibraryPath is { Length: > 0 } custom && Directory.Exists(custom) ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AgentDeck Second Brain");
            CreateVault(vault, Path.Combine(data, "library"));
            if (settings.LibraryPath != vault) { settings = settings with { LibraryPath = vault }; store.Save("settings", settings); }
            RegisterVault(vault, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian", "obsidian.json"));
            if (!ObsidianInstalled() && !store.Load("obsidian-install-tried", false))
            {
                store.Save("obsidian-install-tried", true);
                using var winget = Process.Start(new ProcessStartInfo("winget", "install --id Obsidian.Obsidian -e --silent --accept-source-agreements --accept-package-agreements")
                    { UseShellExecute = false, CreateNoWindow = true });
                if (winget is not null) await winget.WaitForExitAsync();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException) { App.LogError(ex); }
    }

    /// <summary>Makes the vault folders, keeps anything already in the old Library, and marks the folder as an Obsidian vault.</summary>
    internal static void CreateVault(string vault, string oldLibrary)
    {
        foreach (var folder in new[] { "raw", "wiki", ".obsidian" }) Directory.CreateDirectory(Path.Combine(vault, folder));
        if (Directory.Exists(oldLibrary))
            foreach (var file in Directory.GetFiles(oldLibrary))
                if (!File.Exists(Path.Combine(vault, Path.GetFileName(file)))) File.Copy(file, Path.Combine(vault, Path.GetFileName(file)));
        var readme = Path.Combine(vault, "README.md");
        if (!File.Exists(readme))
            File.WriteAllText(readme, "# Second brain\n\nYour notes, shared with every AgentDeck agent. Open this folder in Obsidian to read and edit.\n\n" +
                "- raw/: drop anything here (notes, links, exports).\n- wiki/: clean notes, one idea each. Agents save what is worth keeping here.\n- MAIN.md: goes into every run. Keep it short.\n");
    }

    /// <summary>Adds the vault to Obsidian's vault list (once) and opens it on Obsidian's next start.</summary>
    internal static void RegisterVault(string vault, string obsidianJson)
    {
        var root = File.Exists(obsidianJson) ? JsonNode.Parse(File.ReadAllText(obsidianJson)) as JsonObject ?? [] : [];
        var vaults = root["vaults"] as JsonObject ?? [];
        root["vaults"] = vaults;
        if (vaults.Any(v => string.Equals(v.Value?["path"]?.GetValue<string>(), vault, StringComparison.OrdinalIgnoreCase))) return;
        foreach (var v in vaults) if (v.Value is JsonObject other) other.Remove("open");
        vaults[Guid.NewGuid().ToString("N")[..16]] = new JsonObject { ["path"] = vault, ["ts"] = DateTimeOffset.Now.ToUnixTimeMilliseconds(), ["open"] = true };
        Directory.CreateDirectory(Path.GetDirectoryName(obsidianJson)!);
        File.WriteAllText(obsidianJson, root.ToJsonString());
    }

    private static bool ObsidianInstalled() =>
        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Obsidian", "Obsidian.exe"))
        || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Obsidian", "Obsidian.exe"));
}
