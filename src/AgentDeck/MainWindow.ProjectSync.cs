using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace AgentDeck;

public partial class MainWindow
{
    private void ShowProjectSync(object sender, RoutedEventArgs e)
    {
        if (project is not { } current || activeRun is not null) return;
        var modes = Enum.GetValues<ProjectSyncMode>();
        var mode = new ComboBox { ItemsSource = modes.Select(ProjectSync.Name).ToArray(), SelectedIndex = (int)current.FileSync };
        var folder = new TextBox { Text = current.Root ?? "" };
        var browse = new Button { Content = "Choose folder", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var description = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) };
        var shareTeam = new CheckBox { Content = "Also sync team chat and worker requests in this folder",
            Margin = new Thickness(0, 10, 0, 0) };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        var save = new Button { Content = "Save file sync", Margin = new Thickness(0, 10, 6, 0) };
        var pull = new Button { Content = "Pull updates", Margin = new Thickness(0, 10, 6, 0) };
        var push = new Button { Content = "Push commits", Margin = new Thickness(0, 10, 0, 0) };
        var buttons = new WrapPanel { Children = { save, pull, push } };
        var body = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window { Owner = this, Title = $"Project file sync · {current.Name}", Width = 575,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = body,
            Background = Background, Foreground = Foreground };
        void Field(string label, FrameworkElement control)
        {
            body.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
            AutomationProperties.SetName(control, label);
            body.Children.Add(control);
        }
        Field("Sync method", mode);
        body.Children.Add(description);
        Field("Working project folder", folder);
        body.Children.Add(browse);
        body.Children.Add(shareTeam);
        body.Children.Add(buttons);
        body.Children.Add(status);

        bool busy = false;
        ProjectSyncMode Chosen() => mode.SelectedIndex >= 0 ? modes[mode.SelectedIndex] : ProjectSyncMode.Local;
        void RefreshSyncDialog()
        {
            var chosen = Chosen();
            description.Text = chosen switch
            {
                ProjectSyncMode.GoogleDrive => "Choose the project's folder in Drive for desktop. Google Drive syncs the files you edit there.",
                ProjectSyncMode.Dropbox => "Choose the project's folder in the Dropbox desktop folder. Dropbox syncs the files you edit there.",
                ProjectSyncMode.SharedFolder => "Choose the same shared project folder on each computer, or its local copy in a sync client.",
                ProjectSyncMode.ComposingPc => "On the host, choose the project folder you shared in Windows. On the other PC, choose its network path (for example \\\\HOST\\Project).",
                ProjectSyncMode.GitHub => "Choose the root of a GitHub checkout with a tracking branch. Pull fast-forwards it. Push sends commits on the checked-out branch.",
                _ => "Work directly in this folder on your PC.",
            };
            var git = chosen == ProjectSyncMode.GitHub;
            pull.Visibility = push.Visibility = git ? Visibility.Visible : Visibility.Collapsed;
            shareTeam.Visibility = chosen is ProjectSyncMode.Local or ProjectSyncMode.GitHub ? Visibility.Collapsed : Visibility.Visible;
            mode.IsEnabled = folder.IsEnabled = browse.IsEnabled = save.IsEnabled = pull.IsEnabled = push.IsEnabled = !busy;
        }

        async Task ApplyAsync(bool? transfer)
        {
            if (busy) return;
            var chosen = Chosen();
            var withTeam = shareTeam.Visibility == Visibility.Visible && shareTeam.IsChecked == true;
            busy = true;
            RefreshSyncDialog();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                var root = ProjectSync.Folder(folder.Text);
                ProjectGitTarget? target = null;
                if (chosen == ProjectSyncMode.GitHub)
                {
                    target = await GitWorkspace.TrackingTargetAsync(root, timeout.Token);
                    if (!target.IsGitHub) throw new InvalidOperationException("Both Git URLs for the tracking remote must point to GitHub.");
                }
                if (transfer is bool send && target is not null)
                {
                    if (send && MessageBox.Show(dialog, $"Push committed changes to {target.Remote}/{target.Branch}?",
                        "Push project commits", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                        return;
                    var output = await GitWorkspace.SyncTrackedAsync(root, target, send, timeout.Token);
                    status.Text = string.IsNullOrWhiteSpace(output) ? "Git sync completed." : Cap(output.Trim(), 600);
                }

                var latest = projects.First(p => p.Id == current.Id);
                var updated = latest with { Root = root, FileSync = chosen, Team = withTeam ? root : latest.Team };
                projects[projects.IndexOf(latest)] = updated;
                store.Save("projects", projects);
                ProjectsList.Items.Refresh();
                ProjectsList.SelectedItem = updated;
                if (withTeam)
                {
                    entries = entries.Select(entry => Stamp(entry)).ToList();
                    TeamChat.Merge(entries, TeamChat.ReadOthers(root, machine));
                    SaveEntries();
                    RenderAll();
                }
                RefreshOverview();
                if (transfer is null)
                {
                    ComposerStatus.Text = $"Project folder saved · {ProjectSync.Name(chosen)}.";
                    busy = false;
                    dialog.Close();
                }
                else
                {
                    RefreshTool();
                    _ = RefreshEnvironmentAsync();
                }
            }
            catch (OperationCanceledException) { status.Text = "The Git operation timed out."; }
            catch (Exception ex) { status.Text = ShortError(ex); }
            finally { busy = false; RefreshSyncDialog(); }
        }

        browse.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog { Title = "Choose the project working folder", InitialDirectory = folder.Text };
            if (picker.ShowDialog(dialog) == true) folder.Text = picker.FolderName;
        };
        mode.SelectionChanged += (_, _) => RefreshSyncDialog();
        save.Click += async (_, _) => await ApplyAsync(null);
        pull.Click += async (_, _) => await ApplyAsync(false);
        push.Click += async (_, _) => await ApplyAsync(true);
        dialog.Closing += (_, args) => { if (busy) args.Cancel = true; };
        RefreshSyncDialog();
        dialog.ShowDialog();
    }
}
