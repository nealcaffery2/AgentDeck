using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentDeck;

// Recurring work an agent does on its own: a prompt on a schedule, switched on and off from the agent's profile.
internal sealed record Routine(string Id, string AgentId, string Title, string Prompt, int EveryMinutes, bool WeekdaysOnly, bool On, DateTimeOffset? LastRun = null)
{
    public string Schedule => (EveryMinutes switch
    {
        < 60 => $"Every {EveryMinutes} minutes",
        60 => "Every hour",
        < 1440 => $"Every {EveryMinutes / 60} hours",
        _ => "Every day",
    }) + (WeekdaysOnly ? " on weekdays" : "");

    public bool Due(DateTimeOffset now) => On && (!WeekdaysOnly || now.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
        && (LastRun is not { } last || now - last >= TimeSpan.FromMinutes(EveryMinutes));
}

// The right panel's Overview: the agent's profile and routines, where it works, what fills its context,
// its connectors, the files it produced and the uncommitted changes. Modeled on Codex and Claude's side panels.
public partial class MainWindow
{
    internal List<Routine> routines = [];
    internal List<(string Label, int Chars)> contextParts = [];
    internal const int ContextLimit = 30000;
    private string environmentLine = "", changesLine = "";
    private readonly DispatcherTimer routineClock = new() { Interval = TimeSpan.FromMinutes(1) };

    private void InitOverview()
    {
        routines = store.Load<List<Routine>>("routines", []);
        routineClock.Tick += (_, _) => RunDueRoutine();
        routineClock.Start();
        RefreshOverview();
    }

    internal void RunDueRoutine()
    {
        if (activeRun is not null || project is null) return;
        var now = DateTimeOffset.Now;
        if (routines.FirstOrDefault(r => r.Due(now) && agentProfiles.Any(a => a.Id == r.AgentId)) is not { } routine) return;
        SaveRoutine(routine with { LastRun = now });
        AgentPick.SelectedItem = agentProfiles.First(a => a.Id == routine.AgentId).Name;
        Prompt.Text = routine.Prompt;
        Log($"Routine: {routine.Title}");
        Submit(this, new RoutedEventArgs());
    }

    internal void SaveRoutine(Routine routine)
    {
        routines = routines.Where(r => r.Id != routine.Id).Append(routine).ToList();
        store.Save("routines", routines);
    }

    private TextBlock Head(string text) => new() { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 18, 0, 8) };

    private FrameworkElement Line(string glyph, string text, string? detail = null, Action? click = null, UIElement? right = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        if (right is not null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
        FrameworkElement icon = glyph.StartsWith("brand:") ? Brand.Badge(glyph[6..], 22) : new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Width = 22, Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        words.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 });
        if (detail is { Length: > 0 })
            words.Children.Add(new TextBlock { Text = detail, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Foreground = (Brush)FindResource("Muted") });
        row.Children.Add(words);
        if (click is null) return new Border { Child = row, Padding = new Thickness(8, 6, 8, 6) };
        var button = new Button { Content = row, Style = (Style)FindResource("QuietButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 6, 8, 6) };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    private Border Card(UIElement child) => new() { Child = child, Background = (Brush)FindResource("Control"), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 4) };

    internal void RefreshOverview()
    {
        if (OverviewBody is null) return;
        var body = OverviewBody;
        body.Children.Clear();
        var agent = ActiveAgent is { Id: not "model" } saved ? saved : null;

        // Profile: picture, name and what the agent is doing, then its routines.
        var header = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
        if (agent is not null)
        {
            header.Children.Add(new ContentControl { Content = Avatar(agent, 64), HorizontalAlignment = HorizontalAlignment.Center });
            header.Children.Add(new TextBlock { Text = agent.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
            header.Children.Add(new TextBlock { Text = Stack(agent), Foreground = (Brush)FindResource("Muted"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center });
        }
        else
            header.Children.Add(new TextBlock { Text = AgentPick.SelectedItem as string ?? SmartRouting, FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        body.Children.Add(header);

        var recent = runs.Where(r => r.Project == project?.Id).OrderByDescending(r => r.Updated).Take(3).ToList();
        if (recent.Count > 0)
        {
            body.Children.Add(Head("Activity"));
            var list = new StackPanel();
            foreach (var run in recent)
                list.Children.Add(Line(run.Status.StartsWith("Running") ? "" : run.Status == "Completed" ? "" : "", run.Objective, run.Status));
            body.Children.Add(Card(list));
        }

        if (agent is not null)
        {
            body.Children.Add(Head("Routines"));
            var list = new StackPanel();
            foreach (var routine in routines.Where(r => r.AgentId == agent.Id).OrderBy(r => r.Title))
            {
                var toggle = new CheckBox { Style = (Style)FindResource("Toggle"), IsChecked = routine.On, VerticalAlignment = VerticalAlignment.Center, ToolTip = routine.Prompt };
                System.Windows.Automation.AutomationProperties.SetName(toggle, routine.Title);
                var id = routine.Id;
                toggle.Click += (_, _) => SaveRoutine(routines.First(r => r.Id == id) with { On = toggle.IsChecked == true });
                list.Children.Add(Line("", routine.Title, routine.Schedule, right: toggle));
            }
            list.Children.Add(Line("", "Add a routine", "A prompt this agent runs on a schedule", () => AddRoutine(agent)));
            body.Children.Add(Card(list));
        }

        // Environment: where the agent works.
        body.Children.Add(Head("Environment"));
        var env = new StackPanel();
        env.Children.Add(Line("", "This computer", Environment.MachineName));
        if (project is not null)
            env.Children.Add(Line("", project.Name, project.Root ?? "No folder yet", project.Root is { } root ? () => Process.Start("explorer.exe", $"\"{root}\"") : null));
        if (environmentLine.Length > 0) env.Children.Add(Line("", environmentLine));
        env.Children.Add(Line("", "Library", Library, OpenLibrary));
        body.Children.Add(Card(env));

        // Context: what this chat sends to the model, by part.
        body.Children.Add(ContextSection());

        // Connectors, with a one-click way to connect the rest.
        body.Children.Add(Head("Connectors"));
        var used = sessionActivity.Where(a => a.Kind == ActivityKind.Connector).Select(a => a.Detail).ToHashSet();
        var connectorList = new StackPanel();
        foreach (var def in Connectors.All)
        {
            var on = Connectors.Active.Any(a => a.Id == def.Id);
            var state = new TextBlock { Text = on ? used.Contains(def.Id) ? "Used" : "On" : "Connect", FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource(on ? "Mint" : "Blue") };
            connectorList.Children.Add(Line("brand:" + def.Name, def.Name, null, () => ShowConnectors(this, new RoutedEventArgs()), state));
        }
        body.Children.Add(Card(connectorList));

        // Outputs: files agents changed or handed back this session.
        var outputs = sessionActivity.Where(a => a.Kind == ActivityKind.File).Select(a => a.Detail).Concat(entries.TakeLast(20).SelectMany(e => HandedFiles(e.Text)))
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).Reverse().Take(6).ToList();
        if (outputs.Count > 0)
        {
            body.Children.Add(Head("Outputs"));
            var list = new StackPanel();
            foreach (var file in outputs)
                list.Children.Add(Line("", Path.GetFileName(file), Path.GetDirectoryName(file), () => Process.Start("explorer.exe", $"/select,\"{file}\"")));
            body.Children.Add(Card(list));
        }

        body.Children.Add(Head("Changes"));
        body.Children.Add(Card(Line("", project?.Root is { } changeRoot ? Path.GetFileName(changeRoot) + " · " + environmentLine : "No project folder", changesLine.Length > 0 ? changesLine : project?.Root is null ? "Set a project folder to track changes" : "Working tree is clean",
            () => { if (project?.Root is null && !ChooseFolder()) return; ShowTool("Changes"); if (ChangesOverlay.Visibility != Visibility.Visible) ToggleChangesExpanded(); })));
    }

    private FrameworkElement ContextSection()
    {
        var total = contextParts.Sum(p => p.Chars);
        var percent = Math.Min(100, total * 100 / ContextLimit);
        var colors = new[] { "#4F8DFF", "#E8A27C", "#91E6BC", "#B9A6FF", "#F2C14E", "#7FB2C9", "#D98BB4" };
        var bar = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 8) };
        var legend = new StackPanel();
        var i = 0;
        foreach (var (label, chars) in contextParts.Where(p => p.Chars > 0))
        {
            var color = (Brush)new BrushConverter().ConvertFromString(colors[i++ % colors.Length])!;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(chars, GridUnitType.Star) });
            var piece = new Border { Background = color, Margin = new Thickness(0, 0, 2, 0), CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(piece, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(piece);
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var amount = new TextBlock { Text = $"{Tokens(chars)}  {chars * 100.0 / ContextLimit:0.0}%", Foreground = (Brush)FindResource("Muted"), FontSize = 12 };
            System.Windows.Documents.Typography.SetNumeralAlignment(amount, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(amount, Dock.Right);
            row.Children.Add(amount);
            row.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = color, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock { Text = label, FontSize = 12 });
            legend.Children.Add(row);
        }
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1, ContextLimit - total), GridUnitType.Star) });
        var free = new Border { Background = (Brush)FindResource("Line"), CornerRadius = new CornerRadius(2) };
        Grid.SetColumn(free, bar.ColumnDefinitions.Count - 1);
        bar.Children.Add(free);
        var inner = new StackPanel { Margin = new Thickness(8, 4, 8, 8) };
        inner.Children.Add(bar);
        inner.Children.Add(legend);
        inner.Children.Add(new TextBlock { Text = "Older messages are compacted into a summary automatically. Type /compact to do it now.", Foreground = (Brush)FindResource("Muted"),
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        var expander = new Expander { Header = $"Context  ·  {percent}% used  ·  {Tokens(total)} of {Tokens(ContextLimit)}", Content = inner, Margin = new Thickness(0, 18, 0, 0),
            Foreground = (Brush)FindResource("Text"), IsExpanded = store.Load("context-open", false) };
        expander.Expanded += (_, _) => store.Save("context-open", true);
        expander.Collapsed += (_, _) => store.Save("context-open", false);
        return expander;
    }

    private static string Tokens(int chars) => chars / 4 >= 1000 ? $"{chars / 4000.0:0.#}K" : $"{chars / 4}";

    // Branch, repository and a diff summary for the project folder; cheap git calls, refreshed after each run.
    internal async Task RefreshEnvironmentAsync()
    {
        if (project?.Root is not { } root)
        {
            (environmentLine, changesLine) = ("", "");
            RefreshOverview();
            return;
        }
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var snapshot = await GitChanges.ReadAsync(root, false, timeout.Token);
            if (project?.Root != root) return;
            environmentLine = snapshot.Branch;
            changesLine = snapshot.Files.Length > 0 ? snapshot.Summary : "";
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or OperationCanceledException)
        { environmentLine = "Git unavailable"; changesLine = ShortError(ex); }
        RefreshOverview();
    }

    private void AddRoutine(AgentProfile agent)
    {
        SettingsTitle.Text = $"New routine for {agent.Name}";
        var body = SettingsBody;
        body.Children.Clear();
        var title = new TextBox { MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
        var prompt = new TextBox { MinHeight = 110, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        System.Windows.Automation.AutomationProperties.SetName(title, "Routine name");
        System.Windows.Automation.AutomationProperties.SetName(prompt, "What the agent should do");
        var every = new ComboBox { Style = (Style)FindResource("DeckComboBox"), ItemsSource = new[] { "Every 30 minutes", "Every hour", "Every 4 hours", "Every day" }, SelectedIndex = 1 };
        var weekdays = new CheckBox { Content = "Weekdays only", IsChecked = true, Margin = new Thickness(0, 10, 0, 0) };
        var error = new TextBlock { Foreground = Brushes.IndianRed, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
        var save = new Button { Content = "Save routine", Background = (Brush)FindResource("Mint"), Foreground = (Brush)FindResource("Canvas"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0) };
        save.Click += (_, _) =>
        {
            if (title.Text.Trim().Length == 0 || prompt.Text.Trim().Length == 0) { error.Text = "Give it a name and say what to do."; return; }
            var minutes = new[] { 30, 60, 240, 1440 }[Math.Max(0, every.SelectedIndex)];
            SaveRoutine(new Routine(Guid.NewGuid().ToString("N"), agent.Id, title.Text.Trim(), prompt.Text.Trim(), minutes, weekdays.IsChecked == true, true, DateTimeOffset.Now));
            CloseSettings(this, new RoutedEventArgs());
            RefreshOverview();
        };
        Section(body, "Routine", new TextBlock { Text = "Name", FontSize = 12 }, title, new TextBlock { Text = "What to do each time", FontSize = 12, Margin = new Thickness(0, 10, 0, 0) }, prompt,
            new TextBlock { Text = "How often", FontSize = 12, Margin = new Thickness(0, 10, 0, 0) }, every, weekdays,
            new TextBlock { Text = "Runs in the open project while AgentDeck is open, when no other run is going.", Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        body.Children.Add(save);
        body.Children.Add(error);
        SettingsPanel.Visibility = Visibility.Visible;
        Motion.SlideIn(SettingsPanel);
    }
}
