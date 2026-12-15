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
        // A folder this user may not open (another account's build output) is skipped, not a crash.
        var deep = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        try
        {
            foreach (var root in new[] { Path.Combine(folder, "artifacts", "desktop"), Path.Combine(folder, "src", "AgentDeck", "bin") })
                if (Directory.Exists(root))
                    candidates.AddRange(Directory.EnumerateFiles(root, "AgentDeck.exe", deep));
            // Other worktrees of the same project (A:\AgentDeck-x next to A:\AgentDeck-y) publish builds to their own artifacts folder.
            if (Path.GetDirectoryName(folder) is { } parent)
                foreach (var sibling in Directory.EnumerateDirectories(parent, Path.GetFileName(folder).Split('-')[0] + "*", new EnumerationOptions { IgnoreInaccessible = true }))
                    if (!string.Equals(sibling, folder, StringComparison.OrdinalIgnoreCase) && Path.Combine(sibling, "artifacts", "desktop") is { } other && Directory.Exists(other))
                        candidates.AddRange(Directory.EnumerateFiles(other, "AgentDeck.exe", deep));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return candidates.Where(c => !string.Equals(Path.GetFullPath(c), Path.GetFullPath(running), StringComparison.OrdinalIgnoreCase)
                && File.GetLastWriteTimeUtc(c) > runningTime.AddSeconds(15))
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }
}

public partial class MainWindow
{
    private string? pendingUpdate;
    private string RunningExe => Environment.ProcessPath ?? "";

    // The local look walks build folders, so it runs off the UI thread and every 10 minutes, not every 45 seconds.
    private void StartUpdateWatch()
    {
        _ = CheckForUpdateAsync(false);
        _ = CheckOnlineAsync();
        var timer = new DispatcherTimer(TimeSpan.FromMinutes(10), DispatcherPriority.Background, (_, _) => { if (WindowState != WindowState.Minimized) _ = CheckForUpdateAsync(false); }, Dispatcher);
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
            onlineDigest = SetupDigest(doc.RootElement);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { } // offline: keep the last answer
        await CheckForUpdateAsync(false);
    }

    private string? onlineDigest;

    /// <summary>The SHA-256 GitHub publishes for the release's AgentDeck-Setup.exe (the asset's "sha256:..." digest), or null when there is none.</summary>
    internal static string? SetupDigest(System.Text.Json.JsonElement release) =>
        release.Get("assets").Items().FirstOrDefault(a => a.Str("name") == "AgentDeck-Setup.exe").Str("digest") is { } digest
            && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 71 ? digest[7..].ToLowerInvariant() : null;

    internal async Task<string?> CheckForUpdateAsync(bool asked)
    {
        var running = RunningExe;
        var folder = settings.UpdateFolder.Length > 0 ? settings.UpdateFolder : null;
        var found = running.Length == 0 ? null : await Task.Run(() => UpdateCheck.Newer(running, folder));
        return ShowUpdate(found, asked);
    }

    // Returns the newer build if there is one. The banner only appears when notifications are on (or when you asked by pressing Check now).
    private string? ShowUpdate(string? found, bool asked)
    {
        pendingUpdate = found;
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
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AgentDeck");
            // Digest and installer come from one release read now: "latest" at click time can be newer than the poll that found the update,
            // and a digest from the older release would reject the newer installer.
            using var release = System.Text.Json.JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{Releases}/releases/latest"));
            var tag = release.RootElement.GetProperty("tag_name").GetString() ?? throw new InvalidOperationException("The release has no tag.");
            onlineDigest = SetupDigest(release.RootElement);
            var bytes = await http.GetByteArrayAsync($"https://github.com/{Releases}/releases/download/{Uri.EscapeDataString(tag)}/AgentDeck-Setup.exe");
            // An installer runs with the user's rights: check it against the checksum GitHub publishes, and ask before running one that has none.
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            if (onlineDigest is { } expected && hash != expected)
            {
                UpdateText.Text = "The downloaded installer does not match the checksum GitHub published, so it was not run. Try again later.";
                return;
            }
            if (onlineDigest is null && DeckBox.Show(this, "GitHub did not publish a checksum for this installer, so AgentDeck cannot verify the download.\n\nRun it anyway?",
                    "Unverified installer", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                UpdateText.Text = "Update not installed. Get the installer from agentdeck-preview.pages.dev.";
                return;
            }
            await File.WriteAllBytesAsync(setup, bytes);
            Relaunch(setup); // the installer replaces this install in place and reopens AgentDeck
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException
            or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            UpdateText.Text = "Download failed. Get the installer from agentdeck-preview.pages.dev.";
        }
        finally { UpdateButton.IsEnabled = true; }
    }
    private void DismissUpdate(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    internal void Relaunch(string exe)
    {
        if (live.Count > 0 && DeckBox.Show(this, "A run is in progress. Restart anyway? It will be cancelled.", "Restart AgentDeck", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException) { DeckBox.Show(this, ex.Message, "Restart AgentDeck"); return; }
        Close();
    }
}
