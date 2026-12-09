using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AgentDeck;

// The composer's shortcuts: "/" commands, "@" connectors with a Connect card, the goal question at the start of
// a chat, and compaction so long chats stay cheap. One-off chats end with "finished?" and archive themselves.
internal sealed record ChatGoal(string Kind, string? EndGoal);

public partial class MainWindow
{
    internal static readonly (string Name, string What)[] Commands =
    [
        ("/compact", "Summarize older messages to save context"),
        ("/clear", "Start fresh: the next message ignores earlier ones"),
        ("/finish", "Wrap up this task, compact and archive the chat"),
        ("/goal", "Set or change this chat's end goal"),
        ("/routine", "Add a routine for the selected agent"),
        ("/workers", "Send or review worker requests in this team project"),
        ("/remember", "Save a fact to the selected agent's memory"),
        ("/memory", "Open the selected agent's profile to review its memory"),
        ("/connectors", "Open Connectors"),
        ("/settings", "Open Settings"),
    ];

    private Popup? suggest;
    private const int AutoCompactAt = 40, KeepRecent = 8;

    // ---------- "/" and "@" suggestions ----------

    private void PromptChanged(object sender, TextChangedEventArgs e)
    {
        var token = CurrentToken();
        var items = token.StartsWith('/') && Prompt.Text.TrimStart().StartsWith(token)
            ? Commands.Where(c => c.Name.StartsWith(token, StringComparison.OrdinalIgnoreCase)).Select(c => (Key: c.Name, Title: c.Name, Detail: c.What, Glyph: "/", On: true)).ToList()
            : token.StartsWith('@')
                ? Connectors.All.Where(c => c.Name.StartsWith(token[1..], StringComparison.OrdinalIgnoreCase))
                    .Select(c => (Key: "@" + c.Name, Title: c.Name, Detail: Connectors.Active.Any(a => a.Id == c.Id) ? "Connected" : "Not connected yet", Glyph: c.Name[..1], On: Connectors.Active.Any(a => a.Id == c.Id))).ToList()
                : [];
        if (items.Count == 0) { CloseSuggest(); return; }
        var list = new StackPanel();
        foreach (var item in items)
        {
            var row = new DockPanel();
            var badge = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Background = (Brush)FindResource(item.On ? "Line" : "Control"), Margin = new Thickness(0, 0, 10, 0),
                Child = new TextBlock { Text = item.Glyph, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            words.Children.Add(new TextBlock { Text = item.Detail, Foreground = (Brush)FindResource(item.On ? "Muted" : "Blue"), FontSize = 12 });
            row.Children.Add(words);
            var button = new Button { Content = row, Style = (Style)FindResource("QuietButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 6, 8, 6) };
            System.Windows.Automation.AutomationProperties.SetName(button, item.Title);
            var key = item.Key;
            button.Click += (_, _) => PickSuggestion(key);
            list.Children.Add(button);
        }
        suggest ??= new Popup { PlacementTarget = Prompt, Placement = PlacementMode.Top, AllowsTransparency = true, StaysOpen = false, VerticalOffset = -10 };
        suggest.Child = new Border { Child = list, Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(4), MinWidth = 300, Margin = new Thickness(0, 0, 10, 12) };
        suggest.IsOpen = true;
    }

    private string CurrentToken()
    {
        var before = Prompt.Text[..Math.Min(Prompt.CaretIndex, Prompt.Text.Length)];
        var start = before.LastIndexOfAny([' ', '\n', '\r', '\t']) + 1;
        return before[start..];
    }

    private void CloseSuggest()
    {
        if (suggest is not null) suggest.IsOpen = false;
    }

    internal void PickSuggestion(string key)
    {
        var token = CurrentToken();
        var caret = Prompt.CaretIndex;
        Prompt.Text = Prompt.Text[..(caret - token.Length)] + key + " " + Prompt.Text[caret..];
        Prompt.CaretIndex = caret - token.Length + key.Length + 1;
        CloseSuggest();
        Prompt.Focus();
        if (key.StartsWith('@') && Connectors.All.FirstOrDefault(c => "@" + c.Name == key) is { } def && Connectors.Active.All(a => a.Id != def.Id))
            Conversation.Children.Add(ConnectCard(def));
    }

    private bool SuggestKey(KeyEventArgs e)
    {
        if (suggest is not { IsOpen: true, Child: Border { Child: StackPanel list } }) return false;
        if (e.Key == Key.Escape) { CloseSuggest(); return true; }
        if (e.Key is Key.Tab or Key.Enter && list.Children.OfType<Button>().FirstOrDefault() is { } first)
        {
            first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            return true;
        }
        return false;
    }

    // "Let your agents use AgentMail  [Connect]", like Grok's connector cards.
    internal FrameworkElement ConnectCard(ConnectorDef def)
    {
        var row = new DockPanel();
        var connect = new Button { Content = "Connect", Background = (Brush)FindResource("Text"), Foreground = (Brush)FindResource("Canvas"), FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(16, 6, 16, 6), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(connect, "Connect " + def.Name);
        connect.Click += (_, _) => ShowConnectors(this, new RoutedEventArgs());
        DockPanel.SetDock(connect, Dock.Right);
        row.Children.Add(connect);
        var badge = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = (Brush)FindResource("Text"), Margin = new Thickness(0, 0, 14, 0),
            Child = new TextBlock { Text = def.Name[..1], FontSize = 20, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Canvas"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(badge, Dock.Left);
        row.Children.Add(badge);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = def.Name, FontWeight = FontWeights.SemiBold, FontSize = 15 });
        words.Children.Add(new TextBlock { Text = $"Let your agents use {def.Name}", Foreground = (Brush)FindResource("Muted"), FontSize = 13 });
        row.Children.Add(words);
        return new Border { Child = row, Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 16), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
    }

    // ---------- "/" commands ----------

    // Returns true when the prompt was a command and nothing should be sent to an agent.
    internal bool RunCommand(string prompt)
    {
        var separator = prompt.IndexOfAny([' ', '\t', '\r', '\n']);
        var name = (separator < 0 ? prompt : prompt[..separator]).ToLowerInvariant();
        var rest = prompt.Length > name.Length ? prompt[name.Length..].Trim() : "";
        if (Commands.All(c => c.Name != name)) return false;
        Prompt.Clear();
        CloseSuggest();
        switch (name)
        {
            case "/compact": Compact(0); break;
            case "/clear":
                freshContext = true;
                Note("The next message starts fresh; earlier messages stay here but are not sent.");
                break;
            case "/finish": Finish(); break;
            case "/goal":
                if (rest.Length > 0) SetGoal(new ChatGoal("one-off", rest));
                else AskGoal();
                break;
            case "/routine":
                if (ActiveAgent is { Id: not "model" } agent) AddRoutine(agent);
                else Note("Pick a saved agent under the chat first; routines belong to an agent.");
                break;
            case "/workers": ShowTeamWorkers(); break;
            case "/remember":
                RememberFromComposer(rest);
                break;
            case "/memory":
                if (ActiveAgent is { Id: not "model" } profile) EditAgent(profile);
                else ComposerStatus.Text = "Select a saved agent to review its memory.";
                break;
            case "/connectors": ShowConnectors(this, new RoutedEventArgs()); break;
            case "/settings": ShowSettings(this, new RoutedEventArgs()); break;
        }
        return true;
    }

    private void RememberFromComposer(string fact)
    {
        if (ActiveAgent is not { Id: not "model" } agent)
        {
            Prompt.Text = "/remember " + fact;
            ComposerStatus.Text = "Select a saved agent to remember this fact.";
            return;
        }
        if (fact.Length is 0 or > 500 || fact.Contains('\n') || fact.Contains('\r'))
        {
            Prompt.Text = "/remember " + fact;
            ComposerStatus.Text = "Enter /remember followed by one line of up to 500 characters.";
            return;
        }
        try
        {
            SaveMemories(agent, [fact]);
            ComposerStatus.Text = $"Saved to {agent.Name}'s memory.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Prompt.Text = "/remember " + fact;
            ComposerStatus.Text = "Could not save memory. " + ShortError(ex);
        }
    }

    private void Note(string text) => Conversation.Children.Add(new TextBlock { Text = text, Foreground = (Brush)FindResource("Muted"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 0, 14) });

    // ---------- compaction ----------

    internal string CompactedSummary() => project is null ? "" :
        store.Load($"summary:{project.Id}", "") is { Length: > 0 } summary ? "Summary of earlier messages in this chat:\n" + summary + "\n" : "";

    // ponytail: extractive summary (first lines of each message), free and instant; swap in a local-model summary if it reads too thin.
    internal void Compact(int keep = KeepRecent)
    {
        if (project is null || entries.Count <= keep) { Note("Nothing to compact yet."); return; }
        var old = entries.Take(entries.Count - keep).ToList();
        var lines = old.Where(e => e.Text.Trim().Length > 0)
            .Select(e => $"- {e.Author}: {Cap(TextSafety.Answer(e.Text).Replace('\n', ' ').Trim(), 220)}");
        var summary = (store.Load($"summary:{project.Id}", "") + "\n" + string.Join("\n", lines)).Trim();
        store.Save($"summary:{project.Id}", summary.Length > 6000 ? summary[^6000..] : summary);
        Directory.CreateDirectory(Path.Combine(data, "archive"));
        File.AppendAllLines(Path.Combine(data, "archive", project.Id + ".jsonl"), old.Select(e => JsonSerializer.Serialize(e)));
        entries = entries.Skip(old.Count).ToList();
        store.Save($"entries:{project.Id}", entries);
        Conversation.Children.Clear();
        Note($"Compacted {old.Count} earlier {(old.Count == 1 ? "message" : "messages")} into a summary. The full text is archived.");
        foreach (var entry in entries) RenderEntry(entry);
        RefreshOverview();
    }

    private void AutoCompact()
    {
        if (entries.Count > AutoCompactAt) Compact();
    }

    // ---------- goal at the start of a chat ----------

    internal ChatGoal? Goal => project is null ? null : store.Load<ChatGoal?>($"goal:{project.Id}", null);

    private void SetGoal(ChatGoal goal)
    {
        if (project is null) return;
        store.Save($"goal:{project.Id}", goal);
        Note(goal.Kind == "recurring" ? "Recurring agent: it keeps this chat and can run routines on a schedule." : $"End goal: {goal.EndGoal}");
        RefreshOverview();
    }

    internal string GoalContext() => Goal is { Kind: "one-off", EndGoal: { Length: > 0 } end } ? $"The user's end goal for this chat: {end}. Work toward it and say plainly when it is done.\n" : "";

    // Asked once per new chat: one-off task (with an end goal) or a recurring agent.
    internal void AskGoal()
    {
        var card = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        card.Children.Add(new TextBlock { Text = "What is this chat for?", FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 0, 0, 10) });
        var choices = new WrapPanel();
        Button Choice(string text, Action act)
        {
            var b = new Button { Content = text, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => { choices.IsEnabled = false; act(); };
            return b;
        }
        choices.Children.Add(Choice("One-off task", () =>
        {
            var end = new TextBox { MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(end, "End goal");
            var save = new Button { Content = "Set goal", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 6, 14, 6) };
            save.Click += (_, _) => { if (end.Text.Trim().Length > 0) { SetGoal(new ChatGoal("one-off", end.Text.Trim())); save.IsEnabled = false; Prompt.Focus(); } };
            card.Children.Add(new TextBlock { Text = "What's your end goal? Say what done looks like.", Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 12, 0, 0) });
            card.Children.Add(end);
            card.Children.Add(save);
            end.Focus();
        }));
        choices.Children.Add(Choice("Recurring agent", () =>
        {
            SetGoal(new ChatGoal("recurring", null));
            if (ActiveAgent is { Id: not "model" } agent) AddRoutine(agent);
        }));
        card.Children.Add(choices);
        var box = new Border { Child = card, Background = (Brush)FindResource("Panel"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 12, 16, 12), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        // A new chat asks inside the welcome screen; an existing one asks in the conversation.
        WelcomeGoal.Children.Clear();
        if (WelcomePanel.Visibility == Visibility.Visible) WelcomeGoal.Children.Add(box);
        else Conversation.Children.Add(box);
    }

    // After a one-off run: anything to add or change, or finished?
    private void AskFinished()
    {
        if (Goal is not { Kind: "one-off" }) return;
        var row = new WrapPanel { Margin = new Thickness(14, 0, 0, 16) };
        row.Children.Add(new TextBlock { Text = "Anything to add, remove or change?", Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        var more = new Button { Content = "Change something", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        more.Click += (_, _) => { row.Visibility = Visibility.Collapsed; Prompt.Focus(); };
        var done = new Button { Content = "I'm finished", Padding = new Thickness(12, 6, 12, 6) };
        done.Click += (_, _) => Finish();
        row.Children.Add(more);
        row.Children.Add(done);
        Conversation.Children.Add(row);
    }

    // Compacts the chat, archives it and starts the project's chat clean, so one-off tasks don't pile up.
    internal void Finish()
    {
        if (project is null) return;
        Compact(0);
        store.Save<ChatGoal?>($"goal:{project.Id}", null);
        Conversation.Children.Clear();
        Note("Finished and archived. The summary stays available to the next chat here.");
        Log($"Archived chat in {project.Name}");
        Notify(NotifyEvent.Finished, $"{project.Name}: task finished and archived");
    }
}
