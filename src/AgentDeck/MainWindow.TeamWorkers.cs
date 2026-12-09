using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AgentDeck;

public partial class MainWindow
{
    private bool teamWorkersOpen;

    internal void ShowTeamWorkers()
    {
        if (project is not { Team: { Length: > 0 } folder } current)
        {
            ComposerStatus.Text = "Configure this project as a team project to exchange worker requests.";
            return;
        }
        if (teamWorkersOpen) return;

        var body = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window
        {
            Owner = this, Title = $"Team workers · {current.Name}", Width = 620, Height = 710,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = (System.Windows.Media.Brush)FindResource("Canvas"),
            Foreground = (System.Windows.Media.Brush)FindResource("Text"),
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        var lifetime = new CancellationTokenSource();
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        var recipient = new TextBox { MaxLength = 8, Text = store.Load($"team-worker:{current.Id}", "") };
        var prompt = new TextBox { Height = 82, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MaxLength = TeamWorkers.PromptLimit, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var send = new Button { Content = "Send request", Margin = new Thickness(0, 6, 0, 10), HorizontalAlignment = HorizontalAlignment.Left };
        var refresh = new Button { Content = "Refresh requests", Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
        var requests = new ListBox { Height = 105 };
        var preview = new TextBox { Height = 160, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var model = new ComboBox { ItemsSource = EffectiveRoster().Models.Where(m => m.Completion).Select(m => m.Name).ToArray() };
        model.SelectedItem = settings.LocalModel;
        if (model.SelectedIndex < 0 && model.Items.Count > 0) model.SelectedIndex = 0;
        var run = new Button { Content = "Run and share result", IsEnabled = false, Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left };

        void Field(string label, FrameworkElement control)
        {
            AutomationProperties.SetName(control, label);
            body.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 3) });
            body.Children.Add(control);
        }

        var copyId = new Button { Content = $"Copy my worker ID · {machine}", HorizontalAlignment = HorizontalAlignment.Left };
        copyId.Click += (_, _) =>
        {
            try { Clipboard.SetText(machine); status.Text = "Worker ID copied."; }
            catch (System.Runtime.InteropServices.ExternalException) { status.Text = $"Your worker ID is {machine}."; }
        };
        body.Children.Add(copyId);
        body.Children.Add(new TextBlock
        {
            Text = "Requests and text results sync through this project's shared folder. Review each incoming prompt before running it on your local model.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
        });
        Field("Teammate's worker ID", recipient);
        Field("Prompt to share", prompt);
        body.Children.Add(send);
        body.Children.Add(refresh);
        Field("Recent requests", requests);
        Field("Prompt and result", preview);
        var modelChoice = new DockPanel();
        var modelBadge = new ContentControl { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(modelBadge, Dock.Left);
        modelChoice.Children.Add(modelBadge);
        modelChoice.Children.Add(model);
        Field("Local model for incoming work", modelChoice);
        AutomationProperties.SetName(model, "Local model for incoming work");
        body.Children.Add(run);
        body.Children.Add(status);

        var busy = false;
        void Preview()
        {
            run.IsEnabled = false;
            preview.Clear();
            if (requests.SelectedItem is not TeamWorkRequest request) return;
            preview.Text = request.Prompt;
            var result = TeamWorkers.Result(folder, request);
            if (result is not null) preview.AppendText("\n\nWorker result · review before using\n\n" + result.Text);
            else if (request.To == machine) run.IsEnabled = !busy && model.SelectedIndex >= 0;
        }

        void Refresh(Guid? selected = null)
        {
            selected ??= (requests.SelectedItem as TeamWorkRequest)?.Id;
            var latest = TeamWorkers.ReadRequests(folder, machine);
            requests.ItemsSource = latest;
            requests.SelectedItem = latest.FirstOrDefault(request => request.Id == selected) ?? latest.FirstOrDefault();
            Preview();
        }

        void ShowFailure(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                status.Text = ShortError(ex);
            }
        }

        requests.SelectionChanged += (_, _) => ShowFailure(Preview);
        void UpdateModelBadge() => modelBadge.Content = model.SelectedItem is string name ? ModelIcons.Badge("Ollama · " + name, 22) : null;
        model.SelectionChanged += (_, _) => { UpdateModelBadge(); ShowFailure(Preview); };
        UpdateModelBadge();
        refresh.Click += (_, _) => ShowFailure(() => Refresh());
        send.Click += (_, _) => ShowFailure(() =>
        {
            var request = TeamWorkers.Send(folder, machine, recipient.Text.Trim(), TextSafety.Clean(prompt.Text));
            prompt.Clear();
            store.Save($"team-worker:{current.Id}", request.To);
            Refresh(request.Id);
            status.Text = "Request queued. Your teammate can review it after the shared folder syncs.";
        });
        run.Click += async (_, _) =>
        {
            if (busy || requests.SelectedItem is not TeamWorkRequest request || request.To != machine) return;
            var selected = EffectiveRoster().Models.FirstOrDefault(candidate => candidate.Completion && candidate.Name == model.SelectedItem as string);
            if (settings.LocalPaused || selected is null)
            {
                status.Text = "Enable Ollama and select an available local model.";
                return;
            }
            busy = true;
            run.IsEnabled = false;
            status.Text = $"Running on {selected.Name}…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                var reply = await TeamWorkers.RunAsync(folder, request, machine, selected, timeout.Token);
                status.Text = reply is null ? "This request already has a result." : "Result saved to the project folder for your teammate.";
            }
            catch (OperationCanceledException)
            {
                status.Text = "The worker timed out or was cancelled.";
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                status.Text = ShortError(ex);
            }
            finally
            {
                busy = false;
                if (!lifetime.IsCancellationRequested) ShowFailure(() => Refresh(request.Id));
                else lifetime.Dispose();
            }
        };
        dialog.Closed += (_, _) => { lifetime.Cancel(); if (!busy) lifetime.Dispose(); };
        ShowFailure(() => Refresh());
        teamWorkersOpen = true;
        try { dialog.ShowDialog(); }
        finally { teamWorkersOpen = false; }
    }
}
