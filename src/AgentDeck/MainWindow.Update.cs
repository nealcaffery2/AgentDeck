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
        _ = CheckOnlineAsync();
        var timer = new DispatcherTimer(TimeSpan.FromSeconds(45), DispatcherPriority.Background, (_, _) => CheckForUpdate(false), Dispatcher);
        var online = new DispatcherTimer(TimeSpan.FromMinutes(15), DispatcherPriority.Background, (_, _) => _ = CheckOnlineAsync(), Dispatcher);
        Closed += (_, _) => { timer.Stop(); online.Stop(); };
    }

    // Installed copies have no source folder to watch, so also ask GitHub for the newest public installer (each main commit is a release).
    private const string Releases = "nealcaffery2/AgentDeck";
    private Version? onlineVersion;
    private static Version Running => typeof(MainWindow).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);
    private bool OnlineNewer => onlineVersion is not null && onlineVersion > Running;

    private async Task CheckOnlineAsync()
    {
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AgentDeck");
            using var doc = System.Text.Json.JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Releases}/releases/latest"));
            if (Version.TryParse(doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var latest)) onlineVersion = latest;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { } // offline: keep the last answer
        CheckForUpdate(false);
    }

    // Returns the newer build if there is one. The banner only appears when notifications are on (or when you asked by pressing Check now).
    internal string? CheckForUpdate(bool asked)
    {
        if (asked) _ = CheckOnlineAsync();
        pendingUpdate = RunningExe.Length == 0 ? null : UpdateCheck.Newer(RunningExe, settings.UpdateFolder.Length > 0 ? settings.UpdateFolder : null);
        var online = pendingUpdate is null && OnlineNewer;
        var show = (pendingUpdate is not null || online) && (settings.UpdateNotify || asked);
        UpdateBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.Content = online ? "Download and install" : "Restart now";
        if (show) UpdateText.Text = online ? $"AgentDeck v{onlineVersion} is out (you have v{Running}). Download it now?"
            : $"A newer AgentDeck build is ready ({File.GetLastWriteTime(pendingUpdate!):MMM d, h:mm tt}).";
        return pendingUpdate ?? (online ? $"v{onlineVersion}" : null);
    }

    private async void RestartForUpdate(object sender, RoutedEventArgs e)
    {
        if (pendingUpdate is not null || !OnlineNewer) { Relaunch(pendingUpdate ?? RunningExe); return; }
        UpdateButton.IsEnabled = false;
        UpdateText.Text = $"Downloading AgentDeck v{onlineVersion}…";
        try
        {
            var setup = Path.Combine(Path.GetTempPath(), "AgentDeck-Setup.exe");
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            await File.WriteAllBytesAsync(setup, await http.GetByteArrayAsync($"https://github.com/{Releases}/releases/latest/download/AgentDeck-Setup.exe"));
            Relaunch(setup); // the installer replaces this install in place and reopens AgentDeck
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            UpdateText.Text = "Download failed. Get the installer from agentdeck-preview.pages.dev.";
        }
        finally { UpdateButton.IsEnabled = true; }
    }
    private void DismissUpdate(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    internal void Relaunch(string exe)
    {
        if (activeRun is not null && MessageBox.Show(this, "A run is in progress. Restart anyway? It will be cancelled.", "Restart AgentDeck", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { MessageBox.Show(this, ex.Message, "Restart AgentDeck"); return; }
        Close();
    }
}
