using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AgentDeck;

// Markdown library: one shared folder (point it at an Obsidian vault for context across projects). MAIN.md goes into
// every run; other files are attached to agents one by one, next to each agent's own SOUL.md, MEMORY.md and extra notes.
public partial class MainWindow
{
    internal string Library
    {
        get
        {
            var folder = settings.LibraryPath is { Length: > 0 } custom && Directory.Exists(custom) ? custom : Path.Combine(data, "library");
            Directory.CreateDirectory(folder);
            var main = Path.Combine(folder, "MAIN.md");
            if (!File.Exists(main))
                File.WriteAllText(main, "# Main context\n\nShared with every agent in every project. Keep it short: who you are, how you like work done, standing rules.\n");
            return folder;
        }
    }

    internal static string Cap(string text, int max) => text.Length > max ? text[..max] + "\n[cut]" : text;

    internal string MainContext()
    {
        var text = File.ReadAllText(Path.Combine(Library, "MAIN.md")).Trim();
        return text.Length == 0 ? "" : "Shared library, MAIN.md (applies to every project):\n" + Cap(text, 4000) + "\n";
    }

    internal string[] LibraryFiles() => Directory.EnumerateFiles(Library, "*.md", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(Library, f))
        .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith('.')) && f != "MAIN.md")
        .Order(StringComparer.OrdinalIgnoreCase).Take(300).ToArray();

    internal Capability[] AttachableSkills()
    {
        try { return CapabilityRegistry.Discover(Root).Where(c => c.Kind == "Skill" && c.Portable).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    // Attached library files, attached skills and any extra notes in the agent's folder.
    internal string AgentKnowledge(AgentProfile agent)
    {
        var parts = new List<string>();
        foreach (var file in agent.Files ?? [])
        {
            var full = Path.GetFullPath(Path.Combine(Library, file));
            if (full.StartsWith(Path.GetFullPath(Library), StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                parts.Add($"Library file {file}:\n{Cap(File.ReadAllText(full).Trim(), 6000)}");
        }
        var folder = AgentFolder(agent);
        if (Directory.Exists(folder))
            foreach (var note in Directory.GetFiles(folder, "*.md").Where(f => Path.GetFileName(f) is not ("SOUL.md" or "MEMORY.md")).Order())
                parts.Add($"Your note {Path.GetFileName(note)}:\n{Cap(File.ReadAllText(note).Trim(), 6000)}");
        if (agent.Skills is { Length: > 0 } wanted)
            foreach (var skill in AttachableSkills().Where(s => wanted.Contains(s.Path, StringComparer.OrdinalIgnoreCase)))
            {
                try { parts.Add($"Your skill {skill.Name}:\n{Cap(CapabilityRegistry.Instructions(skill), 6000)}"); }
                catch (InvalidOperationException) { }
            }
        return parts.Count == 0 ? "" : Cap(string.Join("\n\n", parts), 16000) + "\n\n";
    }

    private void OpenLibrary() => Process.Start("explorer.exe", $"\"{Library}\"");

    // Voice: Windows voice typing (Win+H) types into the focused box. Uses the speech model Windows already has.
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    private void Dictate(object sender, RoutedEventArgs e)
    {
        Prompt.Focus();
        Keyboard.Focus(Prompt);
        Dispatcher.InvokeAsync(() =>
        {
            const byte win = 0x5B, h = 0x48;
            const uint up = 2;
            keybd_event(win, 0, 0, 0);
            keybd_event(h, 0, 0, 0);
            keybd_event(h, 0, up, 0);
            keybd_event(win, 0, up, 0);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }
}
