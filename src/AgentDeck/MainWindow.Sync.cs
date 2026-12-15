using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentDeck;

public partial class MainWindow
{
    private CliState[] cliStates = [];
    private DispatcherTimer? syncTimer;

    // Looks for Codex and Claude Code on startup and every minute, so one opened later is picked up without a restart. The scan walks
    // their session folders and lists processes, so it pauses while AgentDeck is minimized.
    private void StartSync()
    {
        RefreshSync();
        syncTimer = new DispatcherTimer(TimeSpan.FromSeconds(60), DispatcherPriority.Background, (_, _) => { if (WindowState != WindowState.Minimized) RefreshSync(); }, Dispatcher);
    }

    private bool syncing;

    private async void RefreshSync()
    {
        if (syncing) return; // a slow disk must not stack scans
        syncing = true;
        CliState[] found;
        try { found = await Task.Run(ExternalCli.Scan); }
        finally { syncing = false; }
        var appeared = found.Where(n => n.Running > 0 && !cliStates.Any(o => o.Name == n.Name && o.Running > 0)).Select(n => n.Name).ToArray();
        cliStates = found;
        SyncStatus.Text = "Sync: " + string.Join("\n" + new string(' ', 6), found.Select(x => x.Status));
        if (appeared.Length > 0 && cliStates.Length > 0) Log("Attached to " + string.Join(" and ", appeared) + " (already open). No second copy started.");
    }

    // Lists recent sessions from both tools. Choosing one follows that folder: it is added as a project if new, then selected.
    private void ShowSync(object sender, RoutedEventArgs e)
    {
        var body = new StackPanel { Margin = new Thickness(16) };
        var dialog = new Window { Owner = LiveOwner(this), Title = "Codex and Claude Code on this PC", Width = 640, Height = 520, Background = (Brush)FindResource("Canvas"),
            Foreground = (Brush)FindResource("Text"), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = body } };
        foreach (var cli in cliStates)
        {
            body.Children.Add(new TextBlock { Text = cli.Status, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) });
            body.Children.Add(new TextBlock { Text = "Sign-in and history stay in their own folders. AgentDeck uses the same installed program and login and never copies credentials.",
                Foreground = (Brush)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            foreach (var session in cli.Recent)
            {
                var row = new Button { Style = (Style)FindResource("QuietButton"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2),
                    Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"{session.Title}\n{session.Folder}  ·  {Ago(new DateTimeOffset(session.When))}" } };
                row.Click += (_, _) => { FollowFolder(session.Folder); dialog.Close(); };
                body.Children.Add(row);
            }
            if (cli.Recent.Length == 0) body.Children.Add(new TextBlock { Text = "No sessions found.", Foreground = (Brush)FindResource("Muted") });
        }
        dialog.ShowDialog();
    }

    private void FollowFolder(string root)
    {
        if (activeRun is not null || !Directory.Exists(root)) return;
        var project = projects.FirstOrDefault(p => string.Equals(p.Root, root, StringComparison.OrdinalIgnoreCase));
        if (project is null)
        {
            project = new Project(Guid.NewGuid().ToString("N"), Path.GetFileName(root.TrimEnd('\\', '/')), root, "General");
            projects.Add(project);
            store.Save("projects", projects);
            ProjectsList.Items.Refresh();
        }
        ProjectsList.SelectedItem = project;
    }
}

// Team projects, who sent what, and per-project settings.
public partial class MainWindow
{
    private string machine = "";
    private DispatcherTimer? teamTimer;

    private void StartTeam()
    {
        machine = store.Load("machine-id", "");
        if (machine.Length == 0) store.Save("machine-id", machine = Guid.NewGuid().ToString("N")[..8]);
        teamTimer = new DispatcherTimer(TimeSpan.FromSeconds(4), DispatcherPriority.Background, async (_, _) =>
        {
            await PollTeamAsync();
            await PollMeshAsync();
            PruneMesh();
        }, Dispatcher);
    }

    internal bool IsTeam => project?.Team is { Length: > 0 };

    // Adds who sent it, when, and which PC it came from. Messages typed here always carry the name set in Settings.
    private Entry Stamp(Entry entry)
    {
        if (machine.Length == 0) machine = store.Load("machine-id", "") is { Length: > 0 } id ? id : "local";
        return entry with
        {
            At = entry.At ?? DateTimeOffset.Now, Id = entry.Id ?? Guid.NewGuid().ToString("N"), Origin = entry.Origin ?? machine,
            Sender = entry.Sender ?? (entry.Author == "You" ? settings.UserName : null)
        };
    }

    private void SaveEntries(string? projectId = null)
    {
        var id = projectId ?? project?.Id;
        if (id is null) return;
        var list = id == project?.Id ? entries : live.TryGetValue(id, out var chat) ? chat.Entries : null;
        if (list is null) return;
        store.Save($"entries:{id}", list);
        if (project is { Team: { } space } && IsCloud(space) && project.Id == id) PushSpace(SpaceId(space), entries);
        else if (project is { Team: { Length: > 0 } folder } && project.Id == id)
        {
            try { TeamChat.Write(folder, machine, entries); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log("Team folder is not writable: " + ex.Message); }
        }
    }

    private bool pollingTeam;
    private string teamStamp = "";

    // A team folder is often a network or synced drive: the reads run off the UI thread, only when a chat file changed, and not while minimized.
    private async Task PollTeamAsync()
    {
        if (pollingTeam || WindowState == WindowState.Minimized || project is not { Team: { Length: > 0 } folder } current || IsCloud(folder) || activeRun is not null) return;
        pollingTeam = true;
        try
        {
            var mine = machine;
            var (stamp, others, complete) = await Task.Run(() =>
            {
                var now = TeamChat.Stamp(folder, mine);
                if (now == teamStamp) return (now, (List<Entry>?)null, false);
                var read = TeamChat.ReadOthers(folder, mine, out var whole);
                return (now, read, whole);
            });
            if (others is null || project?.Id != current.Id || activeRun is not null) return;
            if (complete) teamStamp = stamp; // a file that failed to read keeps the old stamp, so the next poll reads it again
            if (!TeamChat.Merge(entries, others)) return;
            store.Save($"entries:{current.Id}", entries);
            RenderAll();
            Log("Team chat updated from the shared folder.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // folder offline: try again next poll
        finally { pollingTeam = false; }
    }

    private readonly Dictionary<string, DateTime> meshPruned = new(StringComparer.OrdinalIgnoreCase);

    // Mesh job files are never removed by the jobs themselves; clear ones older than a week, at most once a day per folder.
    private void PruneMesh()
    {
        if (project is not { Team: { Length: > 0 } folder } || IsCloud(folder) || meshPruned.TryGetValue(folder, out var last) && DateTime.UtcNow - last < TimeSpan.FromDays(1)) return;
        meshPruned[folder] = DateTime.UtcNow;
        _ = Task.Run(() => TeamWorkers.Prune(folder, DateTime.UtcNow.AddDays(-7)));
    }

    private void RenderAll()
    {
        Conversation.Children.Clear();
        liveRow = null;
        WelcomePanel.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var entry in entries) RenderEntry(entry);
        if (project is { } p && live.TryGetValue(p.Id, out var chat))
        {
            if (chat.Row is { } row) Conversation.Children.Add(liveRow = row);
            if (chat.Pending is { } card) { Conversation.Children.Add(card); WelcomePanel.Visibility = Visibility.Collapsed; }
        }
        ConversationScroll.ScrollToEnd();
    }

    internal void ApplyAppearance() => Appearance.Apply(this, settings.Theme, project?.Background);

    private void ShowProjectSettings(object sender, RoutedEventArgs e)
    {
        if (project is not { } current || activeRun is not null) return;
        var name = new TextBox { Text = current.Name, Margin = new Thickness(0, 4, 0, 12) };
        var team = new CheckBox { Content = "Team project (shared with other computers)", IsChecked = current.Team is { Length: > 0 } };
        var folder = new TextBox { Text = current.Team ?? current.Root ?? "", Margin = new Thickness(0, 4, 0, 6), IsEnabled = team.IsChecked == true };
        var pickFolder = new Button { Content = "Choose shared folder", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = team.IsChecked == true };
        team.Click += (_, _) => folder.IsEnabled = pickFolder.IsEnabled = team.IsChecked == true;
        pickFolder.Click += (_, _) =>
        {
            var pick = new Microsoft.Win32.OpenFolderDialog { Title = "Folder that Syncthing shares between your computers" };
            if (pick.ShowDialog(this) == true) folder.Text = pick.FolderName;
        };
        var background = new TextBox { Text = current.Background ?? "", Margin = new Thickness(0, 4, 0, 6) };
        var pickImage = new Button { Content = "Choose picture", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left };
        pickImage.Click += (_, _) =>
        {
            var pick = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" };
            if (pick.ShowDialog(this) == true) background.Text = pick.FileName;
        };
        var save = new Button { Content = "Save project settings", Background = (Brush)FindResource("Mint"), Foreground = (Brush)FindResource("OnAccent"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 0) };
        var body = new StackPanel { Margin = new Thickness(20) };
        void Note(string text) => body.Children.Add(new TextBlock { Text = text, Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        body.Children.Add(new TextBlock { Text = "Project name" });
        body.Children.Add(name);
        body.Children.Add(team);
        Note("Private projects stay on this PC. A team project keeps its chat in agentdeck-chat inside the shared folder, one file per computer, so Syncthing never hits a conflict.");
        body.Children.Add(folder);
        body.Children.Add(pickFolder);
        body.Children.Add(new TextBlock { Text = "Background picture for this project's window", Margin = new Thickness(0, 14, 0, 0) });
        body.Children.Add(background);
        body.Children.Add(pickImage);
        body.Children.Add(save);
        var dialog = new Window { Owner = LiveOwner(this), Title = "Project settings", Width = 520, SizeToContent = SizeToContent.Height, Background = (Brush)FindResource("Canvas"),
            Foreground = (Brush)FindResource("Text"), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = body, ResizeMode = ResizeMode.NoResize };
        save.Click += (_, _) =>
        {
            var shared = team.IsChecked == true && Directory.Exists(folder.Text.Trim()) ? folder.Text.Trim() : null;
            if (team.IsChecked == true && shared is null) { DeckBox.Show(dialog, "Choose an existing folder for the team project.", "Project settings"); return; }
            var image = background.Text.Trim().Length > 0 && File.Exists(background.Text.Trim()) ? background.Text.Trim() : null;
            var updated = current with { Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : current.Name, Team = IsCloud(current.Team) ? current.Team : shared, Background = image };
            projects[projects.FindIndex(p => p.Id == current.Id)] = updated;
            store.Save("projects", projects);
            project = updated;
            ProjectTitle.Text = updated.Name;
            ProjectsList.Items.Refresh();
            KeepProjectSelected();
            ApplyAppearance();
            if (shared is not null && !IsCloud(current.Team))
            {
                entries = entries.Select(x => Stamp(x)).ToList();
                TeamChat.Merge(entries, TeamChat.ReadOthers(shared, machine));
                SaveEntries();
                RenderAll();
            }
            dialog.Close();
        };
        dialog.ShowDialog();
    }
}
