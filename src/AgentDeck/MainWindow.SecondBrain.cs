using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;

namespace AgentDeck;

// Every user gets a second brain by default: an Obsidian vault that is also AgentDeck's Library, set up from the
// template in SecondBrain/template (rules, translate prompt, wiki index and a blank profile; no one's personal notes),
// with Obsidian installed and the vault registered so it opens straight to it. Users who already have a vault attach it instead.
public partial class MainWindow
{
    internal static string BrainTemplate => Path.Combine(AppContext.BaseDirectory, "SecondBrain", "template");

    private static bool IsDefaultVault(string vault) => Path.GetFullPath(vault).TrimEnd('\\').Equals(Path.GetFullPath(DefaultVault), StringComparison.OrdinalIgnoreCase);

    private static string DefaultVault => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AgentDeck Second Brain");

    private static string ObsidianConfig => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian", "obsidian.json");

    internal const string ProfileInterview =
        "Set up my second brain profile. Ask me a few short questions, one at a time: my name, what I do, what I'm working on, " +
        "how I like answers, and the people I work with most. Then write the answers into wiki/personal/profile.md in my second brain " +
        "(keep its sections and frontmatter, under 40 lines) and put a three-line summary of how to work with me into MAIN.md.";

    internal async Task SetUpSecondBrainAsync()
    {
        try
        {
            var vault = settings.LibraryPath is { Length: > 0 } custom && Directory.Exists(custom) ? custom : DefaultVault;
            // The template fills in only AgentDeck's own vault and vaults the user chose to set up. One attached "as it is" is never changed;
            // a folder picked in Settings keeps the old behavior (folders only).
            var mode = new Dictionary<string, bool>(store.Load("brain-mode", new Dictionary<string, bool>()), StringComparer.OrdinalIgnoreCase);
            var setUp = mode.TryGetValue(vault, out var chosen) ? chosen : (bool?)null;
            if (setUp != false) CreateVault(vault, Path.Combine(data, "library"), setUp == true || IsDefaultVault(vault) ? BrainTemplate : null);
            if (settings.LibraryPath != vault) { settings = settings with { LibraryPath = vault }; store.Save("settings", settings); }
            RegisterVault(vault, ObsidianConfig);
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

    /// <summary>Makes the vault folders, keeps anything already in the old Library, and adds the template files the vault lacks.</summary>
    internal static void CreateVault(string vault, string oldLibrary, string? template = null)
    {
        foreach (var folder in new[] { "raw", "wiki", ".obsidian" }) Directory.CreateDirectory(Path.Combine(vault, folder));
        if (Directory.Exists(oldLibrary))
            foreach (var file in Directory.GetFiles(oldLibrary))
                if (!File.Exists(Path.Combine(vault, Path.GetFileName(file)))) File.Copy(file, Path.Combine(vault, Path.GetFileName(file)));
        if (template is not null) SeedVault(vault, template);
    }

    /// <summary>Copies each template file the vault does not have yet. Never overwrites or removes anything. Returns how many were added.</summary>
    internal static int SeedVault(string vault, string template)
    {
        if (!Directory.Exists(template)) return 0;
        var added = 0;
        foreach (var file in Directory.GetFiles(template, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(vault, Path.GetRelativePath(template, file));
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
            added++;
        }
        return added;
    }

    /// <summary>Points the Library at a vault the user already has. setUp: add the missing template pieces (true) or use it as it is (false).</summary>
    internal void AttachVault(string vault, bool setUp)
    {
        if (setUp) CreateVault(vault, Path.Combine(data, "library"), BrainTemplate);
        var mode = new Dictionary<string, bool>(store.Load("brain-mode", new Dictionary<string, bool>()), StringComparer.OrdinalIgnoreCase) { [vault] = setUp };
        store.Save("brain-mode", mode);
        settings = settings with { LibraryPath = vault };
        store.Save("settings", settings);
        RegisterVault(vault, ObsidianConfig);
    }

    /// <summary>The tour's second brain step: where it is, open it, attach your own instead, fill in the profile.</summary>
    private FrameworkElement SecondBrainChoice()
    {
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        var where = new System.Windows.Controls.TextBlock { Foreground = System.Windows.Media.Brushes.White, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        void Say() => where.Text = "Your second brain: " + Library;
        System.Windows.Controls.Button Make(string text)
        {
            return new System.Windows.Controls.Button { Content = text, Style = (Style)FindResource("QuietButton"), Foreground = System.Windows.Media.Brushes.White,
                Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8) };
        }
        var row = new System.Windows.Controls.WrapPanel();
        var open = Make("Open in Obsidian");
        open.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("obsidian://open?path=" + Uri.EscapeDataString(Library)) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { Process.Start(new ProcessStartInfo(Library) { UseShellExecute = true }); } // Obsidian not installed yet: show the folder
        };
        var attach = Make("Use my own vault…");
        attach.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Your existing second brain or Obsidian vault" };
            if (dialog.ShowDialog(tourWindow ?? this) != true) return;
            var folder = dialog.FolderName;
            var empty = !Directory.EnumerateFileSystemEntries(folder).Any();
            var answer = empty ? MessageBoxResult.Yes : MessageBox.Show(tourWindow ?? this,
                "Add the second brain setup to this vault?\n\nAgentDeck adds only what is missing: CLAUDE.md, AGENTS.md, prompts/translate.md, raw/, wiki/ with an index and a blank profile. " +
                "Nothing you already have is changed or removed.\n\nChoose No to use the vault as it is.", "Use my own vault", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) return;
            try { AttachVault(folder, answer == MessageBoxResult.Yes); Say(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { where.Text = ShortError(ex); }
        };
        var profile = Make("Fill in my profile");
        profile.Click += (_, _) =>
        {
            NewChat();
            Prompt.Text = ProfileInterview;
            where.Text = "Ready in a new chat. Send it after the tour.";
        };
        row.Children.Add(open); row.Children.Add(attach); row.Children.Add(profile);
        Say();
        panel.Children.Add(where);
        panel.Children.Add(row);
        return panel;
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
