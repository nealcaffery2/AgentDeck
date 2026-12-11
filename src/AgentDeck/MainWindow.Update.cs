using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace AgentDeck;

// Finds a newer AgentDeck build on this PC (a published install or a fresh build in the source folder) and lets you restart into it.
internal static class UpdateCheck
{
    public static string? SourceFolder(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "src", "AgentDeck", "AgentDeck.csproj"))) return dir.FullName;
        return null;
    }

    /// <summary>Newest AgentDeck.exe under the source folder that is clearly newer than the running one, or null.</summary>
    public static string? Newer(string running, string? folder)
    {
        folder ??= SourceFolder(Path.GetDirectoryName(running)!);
        if (folder is null || !Directory.Exists(folder)) return null;
        var runningTime = File.GetLastWriteTimeUtc(running);
        var candidates = new List<string>();
        foreach (var root in new[] { Path.Combine(folder, "artifacts", "desktop"), Path.Combine(folder, "src", "AgentDeck", "bin") })
            if (Directory.Exists(root))
                candidates.AddRange(Directory.EnumerateFiles(root, "AgentDeck.exe", SearchOption.AllDirectories));
        // Other worktrees of the same project (A:\AgentDeck-x next to A:\AgentDeck-y) publish builds to their own artifacts folder.
        if (Path.GetDirectoryName(folder) is { } parent)
            foreach (var sibling in Directory.EnumerateDirectories(parent, Path.GetFileName(folder).Split('-')[0] + "*"))
                if (!string.Equals(sibling, folder, StringComparison.OrdinalIgnoreCase) && Path.Combine(sibling, "artifacts", "desktop") is { } other && Directory.Exists(other))
                    candidates.AddRange(Directory.EnumerateFiles(other, "AgentDeck.exe", SearchOption.AllDirectories));
        return candidates.Where(c => !string.Equals(Path.GetFullPath(c), Path.GetFullPath(running), StringComparison.OrdinalIgnoreCase)
                && File.GetLastWriteTimeUtc(c) > runningTime.AddSeconds(15))
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }
}

public partial class MainWindow
{
    private string? pendingUpdate;
    private string RunningExe => Environment.ProcessPath ?? "";

    private void StartUpdateWatch()
    {
        CheckForUpdate(false);
        var timer = new DispatcherTimer(TimeSpan.FromSeconds(45), DispatcherPriority.Background, (_, _) => CheckForUpdate(false), Dispatcher);
        Closed += (_, _) => timer.Stop();
    }

    // Returns the newer build if there is one. The banner only appears when notifications are on (or when you asked by pressing Check now).
    internal string? CheckForUpdate(bool asked)
    {
        pendingUpdate = RunningExe.Length == 0 ? null : UpdateCheck.Newer(RunningExe, settings.UpdateFolder.Length > 0 ? settings.UpdateFolder : null);
        var show = pendingUpdate is not null && (settings.UpdateNotify || asked);
        UpdateBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) UpdateText.Text = $"A newer AgentDeck build is ready ({File.GetLastWriteTime(pendingUpdate!):MMM d, h:mm tt}).";
        return pendingUpdate;
    }

    private void RestartForUpdate(object sender, RoutedEventArgs e) => Relaunch(pendingUpdate ?? RunningExe);
    private void DismissUpdate(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    internal void Relaunch(string exe)
    {
        if (activeRun is not null && MessageBox.Show(this, "A run is in progress. Restart anyway? It will be cancelled.", "Restart AgentDeck", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { MessageBox.Show(this, ex.Message, "Restart AgentDeck"); return; }
        Close();
    }
}
