using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AgentDeck;

public partial class MainWindow
{
    private CliState[] cliStates = [];
    private DispatcherTimer? syncTimer;

    // Looks for Codex and Claude Code on startup and every 15 seconds, so one opened later is picked up without a restart.
    private void StartSync()
    {
        RefreshSync();
        syncTimer = new DispatcherTimer(TimeSpan.FromSeconds(15), DispatcherPriority.Background, (_, _) => RefreshSync(), Dispatcher);
    }

    private async void RefreshSync()
    {
        var found = await Task.Run(ExternalCli.Scan);
        var appeared = found.Where(n => n.Running > 0 && !cliStates.Any(o => o.Name == n.Name && o.Running > 0)).Select(n => n.Name).ToArray();
        cliStates = found;
        SyncStatus.Text = "Sync: " + string.Join("\n" + new string(' ', 6), found.Select(x => x.Status));
        if (appeared.Length > 0 && cliStates.Length > 0) Log("Attached to " + string.Join(" and ", appeared) + " (already open). No second copy started.");
    }

    // Lists recent sessions from both tools. Choosing one follows that folder: it is added as a project if new, then selected.
    private void ShowSync(object sender, RoutedEventArgs e)
    {
        var body = new StackPanel { Margin = new Thickness(16) };
        var dialog = new Window { Owner = this, Title = "Codex and Claude Code on this PC", Width = 640, Height = 520, Background = (System.Windows.Media.Brush)FindResource("Canvas"),
            Foreground = (System.Windows.Media.Brush)FindResource("Text"), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = body } };
        foreach (var cli in cliStates)
        {
            body.Children.Add(new TextBlock { Text = cli.Status, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) });
            body.Children.Add(new TextBlock { Text = "Sign-in and history stay in their own folders. AgentDeck uses the same installed program and login and never copies credentials.",
                Foreground = (System.Windows.Media.Brush)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            foreach (var session in cli.Recent)
            {
                var row = new Button { Style = (Style)FindResource("QuietButton"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2),
                    Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"{session.Title}\n{session.Folder}  ·  {Ago(new DateTimeOffset(session.When))}" } };
                row.Click += (_, _) => { FollowFolder(session.Folder); dialog.Close(); };
                body.Children.Add(row);
            }
            if (cli.Recent.Length == 0) body.Children.Add(new TextBlock { Text = "No sessions found.", Foreground = (System.Windows.Media.Brush)FindResource("Muted") });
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
