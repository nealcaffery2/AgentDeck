using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentDeck;

public partial class MainWindow
{
    private Roster roster = new(false, false, []);
    private List<Assignment> usage = [];
    private List<RunRecord> runs = [];
    private CancellationTokenSource? activeRun;
    private int healthGeneration;
    private string Workspace => Path.Combine(data, "provider-workspace");

    private void InitializeRuntime()
    {
        usage = store.Load<List<Assignment>>("assignments", []);
        runs = store.Load<List<RunRecord>>("runs", []);
        for (var i = 0; i < runs.Count; i++)
        {
            var run = runs[i];
            if (run.Status != "Running") continue;
            runs[i] = run with { Status = "Interrupted", Updated = DateTimeOffset.Now };
            Log($"{run.Id[..8]} · Interrupted during a previous session.");
        }
        store.Save("runs", runs);
        Closing += OnClosing;
        RefreshUsage();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (activeRun is null) return;
        e.Cancel = true;
        activeRun.Cancel();
        ExecutionStatus.Text = "Cancelling. Close again after the run stops.";
    }

    private async void UpdateHealth()
    {
        var generation = ++healthGeneration;
        var snapshot = settings;
        CodexHealth.Text = HealthText("Codex", "codex", snapshot.CodexPaused);
        ClaudeHealth.Text = HealthText("Claude Code", "claude", snapshot.ClaudePaused);
        LocalHealth.Text = snapshot.LocalPaused ? "Ollama · Paused" : "Ollama · Checking local service";
        var results = await Task.WhenAll(CheckCodex(snapshot), CheckClaude(snapshot));
        LocalModel[] models = [];
        try
        {
            if (!snapshot.LocalPaused)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(7));
                models = await OllamaClient.DiscoverAsync(timeout.Token);
            }
        }
        catch (Exception) { /* Health display reports unavailability. */ }
        if (generation != healthGeneration)
            return;
        roster = new Roster(results[0].Ready, results[1].Ready, models);
        CodexHealth.Text = results[0].Label;
        ClaudeHealth.Text = results[1].Label;
        LocalHealth.Text = snapshot.LocalPaused ? "Ollama · Paused" : models.Length == 0
            ? "Ollama · No local models available" : $"Ollama · {models.Length} local models ({models.Count(m => m.Vision)} vision)";
        if (activeRun is null)
            ComposerStatus.Text = "Read-only assistant runs · project folders are private unless you explicitly attach content.";
    }

    private async Task<(bool Ready, string Label)> CheckCodex(Settings snapshot)
    {
        if (snapshot.CodexPaused || ToolPath.Find("codex") is null)
            return (false, HealthText("Codex", "codex", snapshot.CodexPaused));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(9));
        try
        {
            using var codex = new CodexClient(Workspace);
            var plan = await codex.InitializeAsync(timeout.Token);
            var limits = await codex.GetLimitsAsync(timeout.Token);
            return (limits.CanRun, $"Codex · {plan}\n{limits.Display}");
        }
        catch (Exception ex) { return (false, $"Codex · {ShortError(ex)}"); }
    }

    private async Task<(bool Ready, string Label)> CheckClaude(Settings snapshot)
    {
        if (snapshot.ClaudePaused || ToolPath.Find("claude") is null)
            return (false, HealthText("Claude Code", "claude", snapshot.ClaudePaused));
        if (!snapshot.ClaudeCreditsOff)
            return (false, "Claude Code · Confirm usage credits are off in Settings.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(9));
        try
        {
            await ClaudeClient.VerifyAsync(Workspace, timeout.Token);
            return (true, "Claude Code · Subscription CLI ready");
        }
        catch (Exception ex) { return (false, $"Claude Code · {ShortError(ex)}"); }
    }

    private async void Submit(object sender, RoutedEventArgs e)
    {
        if (project is null || activeRun is not null || string.IsNullOrWhiteSpace(Prompt.Text))
            return;
        var prompt = TextSafety.Clean(Prompt.Text.Trim());
        var images = draft.Where(x => x.IsImage).ToArray();
        var delegated = DelegateTask.IsChecked == true;
        (Agent Agent, LocalModel? Model) route;
        string context;
        try
        {
            if (images.Length > 6 || images.Sum(x => x.Bytes) > 24 * 1024 * 1024)
                throw new InvalidOperationException("A run can use up to six images totaling 24 MB.");
            if (images.Any(x => Path.GetExtension(x.Path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg")))
                throw new InvalidOperationException("Model input supports PNG and JPEG. You can preview other image formats in AgentDeck.");
            var skillText = selectedSkills.Select(CapabilityRegistry.Instructions).ToArray();
            context = BuildContext(prompt, draft);
            if (skillText.Length > 0)
                context += "\n\nUser-selected skills:\n" + string.Join("\n\n", skillText);
            if (context.Length > 30000)
                throw new InvalidOperationException("Selected skills and attachments exceed the context limit.");
            route = Coordinator.Route(settings, roster, usage, images.Length > 0, Coordinator.IsSimple(prompt), delegated, DateTimeOffset.Now);
        }
        catch (Exception ex) { ComposerStatus.Text = ShortError(ex); return; }

        var run = new RunRecord(Guid.NewGuid().ToString("N"), project.Id, prompt[..Math.Min(180, prompt.Length)], "Running", DateTimeOffset.Now);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        activeRun = cancellation;
        SetBusy(true);
        TextBox? streaming = null;
        var status = "Completed";
        try
        {
            UpdateRun(run);
            AddEntry(new Entry("You", prompt, draft.ToArray()));
            Prompt.Clear();
            selectedSkills = [];
            RefreshSkillsLabel();
            draft.Clear();
            RefreshDraft();
            await Coordinator.RunAsync(Workspace, route, context, images, delegated, ShowEvent, RecordAssignment, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            status = "Cancelled or timed out";
            AddEntry(new Entry("AgentDeck", "The run was cancelled or reached its eight-minute time limit.", []));
        }
        catch (Exception ex)
        {
            status = "Failed";
            AddEntry(new Entry("AgentDeck", ShortError(ex), []));
            Log($"{run.Id[..8]} · {ShortError(ex)}");
        }
        finally
        {
            try
            {
                if (streaming is not null && streaming.Text.Length == 0)
                    streaming.Text = status;
                UpdateRun(run with { Status = status, Updated = DateTimeOffset.Now });
                ExecutionStatus.Text = status;
                Log($"{run.Id[..8]} · {status}");
            }
            finally
            {
                activeRun = null;
                SetBusy(false);
            }
        }

        void ShowEvent(RunEvent item)
        {
            var label = item.Agent == Agent.Ollama && route.Model is LocalModel model ? $"Ollama / {model.Name}" : item.Agent.ToString();
            if (item.Output is null)
            {
                Log($"{run.Id[..8]} · {label} · {item.Stage}");
                ExecutionStatus.Text = item.Stage;
                if (!item.Final)
                    streaming = RenderEntry(new Entry($"{label} · {item.Stage}", "", []));
                return;
            }
            if (streaming is null) return;
            streaming.Text = item.Output;
            ConversationScroll.ScrollToEnd();
            if (!item.Final) return;
            entries.Add(new Entry($"{label} · {item.Stage}", item.Output, []));
            store.Save($"entries:{run.Project}", entries);
            streaming = null;
        }
    }

    private string BuildContext(string prompt, List<Attachment> attachments)
    {
        var context = new StringBuilder("Use the supplied context. If a file operation is requested, explain what to change and return the proposed content.\n");
        foreach (var entry in entries.TakeLast(4))
        {
            if (entry.Text.Length == 0) continue;
            context.AppendLine($"{entry.Author}: {entry.Text[..Math.Min(900, entry.Text.Length)]}");
        }
        context.AppendLine($"Current user request:\n{prompt}");
        foreach (var attachment in attachments.Where(x => !x.IsImage))
        {
            if (attachment.Bytes > 20000 || Path.GetExtension(attachment.Name).ToLowerInvariant() is not
                (".txt" or ".md" or ".log" or ".json" or ".xml" or ".cs" or ".cpp" or ".h" or ".psc" or ".ini" or ".yaml" or ".yml" or ".toml" or ".csv" or ".csproj" or ".sln" or ".xaml" or ".py" or ".js" or ".ts" or ".css" or ".html"))
                throw new InvalidOperationException($"{attachment.Name} is saved as an attachment. Model context requires a supported text file under 20 KB.");
            var text = File.ReadAllText(attachment.Path);
            if (text.Contains('\0') || TextSafety.Clean(text) != text)
                throw new InvalidOperationException($"{attachment.Name} appears to contain binary data or credentials. Attach a sanitized copy.");
            context.AppendLine($"\nAttached document {attachment.Name}:\n{text}");
        }
        if (context.Length > 26000)
            throw new InvalidOperationException("The combined context exceeds 26,000 characters. Shorten the prompt or remove attachments.");
        return context.ToString();
    }

    private void SetBusy(bool busy)
    {
        ProjectsList.IsEnabled = !busy;
        RunButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
    }

    private void CancelTask(object sender, RoutedEventArgs e) => activeRun?.Cancel();

    private void UpdateRun(RunRecord run)
    {
        runs.RemoveAll(x => x.Id == run.Id);
        runs.Add(run);
        if (runs.Count > 120) runs.RemoveRange(0, runs.Count - 120);
        store.Save("runs", runs);
    }

    private void RecordAssignment(Assignment item)
    {
        usage.Add(item);
        usage.RemoveAll(x => x.At < DateTimeOffset.Now.AddDays(-30));
        store.Save("assignments", usage);
        RefreshUsage();
    }

    private void RefreshUsage()
    {
        var cutoff = DateTimeOffset.Now.AddDays(-7);
        UsageText.Text = "7-day usage · input / output tokens\n" + string.Join("\n", Enum.GetValues<Agent>().Select(agent =>
        {
            var recent = usage.Where(x => x.Agent == agent && x.At >= cutoff).ToArray();
            var counted = recent.Where(x => x.Input.HasValue && x.Output.HasValue).ToArray();
            var tokens = counted.Length == 0 ? "unreported" : $"{counted.Sum(x => (long)x.Input!.Value):N0} / {counted.Sum(x => (long)x.Output!.Value):N0}";
            return $"{agent} · {recent.Count(x => x.Succeeded)}/{recent.Length} complete · {tokens}";
        }));
    }

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {TextSafety.Clean(message)}";
        Activity.Children.Insert(0, new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 8) });
        if (Activity.Children.Count > 60) Activity.Children.RemoveAt(60);
        try { File.AppendAllText(Path.Combine(data, $"activity-{DateTime.Now:yyyy-MM-dd}.log"), line + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string ShortError(Exception ex)
    {
        var message = TextSafety.Clean(ex.Message);
        return message[..Math.Min(450, message.Length)];
    }
}
