using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentDeck;

public partial class MainWindow
{
    private Capability[] selectedSkills = [];

    // Skill files turned on for every chat and agent ("Everywhere").
    internal string[] GlobalSkillPaths => store.Load<string[]>("skills-global", []);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
        { "the", "and", "for", "with", "how", "can", "you", "want", "need", "help", "make", "into", "from", "that", "this", "your", "some", "about", "what" };

    // Ranks skills for "what do you want to do": a word in the name counts most, then the description and kind.
    internal static Capability[] RankSkills(IEnumerable<Capability> all, string query)
    {
        var words = query.Split([' ', ',', '.', '/', '-'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 1 && !StopWords.Contains(w)).ToArray();
        if (words.Length == 0) return all.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        return all.Select(s => (Skill: s, Score: words.Sum(w =>
                (s.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ? 4 : 0) +
                (s.Description.Contains(w, StringComparison.OrdinalIgnoreCase) ? 1 : 0) +
                (s.Kind.Contains(w, StringComparison.OrdinalIgnoreCase) ? 1 : 0))))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.Skill.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Skill).ToArray();
    }

    private async void ShowSkills(object sender, RoutedEventArgs e)
    {
        if (activeRun is not null) return;
        var root = project?.Root;
        SkillsButton.IsEnabled = false;
        Capability[] items;
        try { items = await Task.Run(() => CapabilityRegistry.Discover(root)); }
        catch (Exception ex) { ComposerStatus.Text = ShortError(ex); return; }
        finally { SkillsButton.IsEnabled = true; }
        items = items.DistinctBy(s => s.Path, StringComparer.OrdinalIgnoreCase).ToArray();

        // FindResource has intermittently come back empty right here (the first lookup after the scan), which crashed Skills.
        // ponytail: falls back to the dictionary, then the theme palette; the log line says which, to find the real cause.
        Brush B(string key) => TryFindResource(key) as Brush ?? Appearance.Brush(key);
        var dialog = new Window { Owner = LiveOwner(this), Title = "Skills", Width = 980, Height = 700, MinWidth = 640, MinHeight = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = B("Canvas"), Foreground = B("Text"), Icon = Icon };
        var page = new DockPanel { Margin = new Thickness(24, 20, 24, 18) };
        dialog.Content = page;

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(head, Dock.Top); page.Children.Add(head);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(tabs, Dock.Right); head.Children.Add(tabs);
        head.Children.Add(new StackPanel { Children = {
            new TextBlock { Text = "Skills", FontSize = 22, FontWeight = FontWeights.SemiBold },
            new TextBlock { Text = $"{items.Length} on this PC. Search for what you want done, then turn a skill on everywhere, attach it to an agent, or use it in this chat.",
                Foreground = B("Muted"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) } } });

        var search = new TextBox { FontSize = 15, MinHeight = 44, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(search, "What do you want to do?");
        var hint = new TextBlock { Text = "What do you want to do?  e.g. edit a video, write SEO copy, review my code", Foreground = B("Muted"), FontSize = 15,
            IsHitTestVisible = false, Margin = new Thickness(18, 12, 0, 0) };
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var searchHost = new Grid { Children = { search, hint } };
        var status = new TextBlock { Foreground = B("Muted"), FontSize = 12, Margin = new Thickness(2, 0, 0, 8) };
        var results = new StackPanel();
        var findView = new DockPanel();
        DockPanel.SetDock(searchHost, Dock.Top); DockPanel.SetDock(status, Dock.Top);
        findView.Children.Add(searchHost); findView.Children.Add(status);
        findView.Children.Add(new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var stacksList = new StackPanel();
        var stacksView = new ScrollViewer { Content = stacksList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
        var body = new Grid { Children = { findView, stacksView } };
        page.Children.Add(body);

        Border Card(UIElement child) => new() { Background = B("Panel"), BorderBrush = B("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 8), Child = child };
        Border Chip(string text) => new() { Background = B("Control"), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 4, 6, 0),
            Child = new TextBlock { Text = text, FontSize = 11.5, Foreground = B("Muted") } };
        CheckBox Switch(string label, bool on, bool enabled = true) => new() { Style = (Style)FindResource("Toggle"), IsChecked = on, IsEnabled = enabled, ToolTip = label,
            Content = new TextBlock { Text = label, FontSize = 12, Foreground = B("Muted"), Margin = new Thickness(6, 0, 0, 0) }, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

        void SetGlobal(string path, bool on)
        {
            var next = GlobalSkillPaths.Where(p => !p.Equals(path, StringComparison.OrdinalIgnoreCase)).ToList();
            if (on) next.Add(path);
            store.Save("skills-global", next.ToArray());
        }

        Button AgentsButton(Capability skill)
        {
            int Count() => agentProfiles.Count(a => a.Skills?.Contains(skill.Path, StringComparer.OrdinalIgnoreCase) == true);
            var button = new Button { Style = (Style)FindResource("QuietButton"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(14, 0, 0, 0), IsEnabled = skill.Portable,
                Content = Count() is var n && n > 0 ? $"On {n} agent{(n == 1 ? "" : "s")}  ▾" : "Agents  ▾", ToolTip = "Attach to or detach from your agents" };
            button.Click += (_, _) =>
            {
                var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                if (agentProfiles.Count == 0) menu.Items.Add(new MenuItem { Header = "No agents yet. Make one from a stack.", IsEnabled = false });
                foreach (var agent in agentProfiles.ToList())
                {
                    var item = new MenuItem { Header = agent.Name, IsCheckable = true, StaysOpenOnClick = true, IsChecked = agent.Skills?.Contains(skill.Path, StringComparer.OrdinalIgnoreCase) == true };
                    item.Click += (_, _) =>
                    {
                        var current = agentProfiles.First(a => a.Id == agent.Id);
                        var skills = (current.Skills ?? []).Where(p => !p.Equals(skill.Path, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (item.IsChecked) skills.Add(skill.Path);
                        SaveAgent(current with { Skills = skills.ToArray() });
                        button.Content = Count() is var c && c > 0 ? $"On {c} agent{(c == 1 ? "" : "s")}  ▾" : "Agents  ▾";
                    };
                    menu.Items.Add(item);
                }
                menu.IsOpen = true;
            };
            return button;
        }

        UIElement SkillCard(Capability skill)
        {
            var row = new DockPanel();
            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(controls, Dock.Right); row.Children.Add(controls);
            var everywhere = Switch("Everywhere", GlobalSkillPaths.Contains(skill.Path, StringComparer.OrdinalIgnoreCase), skill.Portable);
            everywhere.Click += (_, _) => SetGlobal(skill.Path, everywhere.IsChecked == true);
            var chat = Switch("This chat", selectedSkills.Any(s => s.Path == skill.Path), skill.Portable);
            chat.Click += (_, _) =>
            {
                selectedSkills = chat.IsChecked == true ? [.. selectedSkills.Where(s => s.Path != skill.Path), skill] : selectedSkills.Where(s => s.Path != skill.Path).ToArray();
                RefreshSkillsLabel();
            };
            controls.Children.Add(everywhere); controls.Children.Add(AgentsButton(skill)); controls.Children.Add(chat);
            var text = new StackPanel();
            var title = new WrapPanel();
            title.Children.Add(new TextBlock { Text = skill.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(Chip(skill.Ecosystem));
            if (!skill.Portable) title.Children.Add(Chip("needs its own app"));
            text.Children.Add(title);
            text.Children.Add(new TextBlock { Text = skill.Description.Length > 0 ? skill.Description : "No description.", TextWrapping = TextWrapping.Wrap, MaxHeight = 40,
                TextTrimming = TextTrimming.CharacterEllipsis, Foreground = B("Muted"), FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), ToolTip = skill.Description });
            row.Children.Add(text);
            return Card(row);
        }

        void Refresh()
        {
            var ranked = RankSkills(items, search.Text);
            var on = GlobalSkillPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (search.Text.Trim().Length == 0) ranked = ranked.OrderByDescending(s => on.Contains(s.Path)).ToArray();
            results.Children.Clear();
            foreach (var skill in ranked.Take(60)) results.Children.Add(SkillCard(skill));
            status.Text = search.Text.Trim().Length == 0
                ? $"{on.Count} on everywhere · showing {Math.Min(60, ranked.Length)} of {items.Length}. Type what you want to do to find the right ones."
                : ranked.Length == 0 ? "No skills match. Try other words, or open Stacks for ready-made kits." : $"{ranked.Length} match · best first";
        }
        search.TextChanged += (_, _) => Refresh();

        void RenderStacks()
        {
            stacksList.Children.Clear();
            stacksList.Children.Add(new TextBlock { Text = "Ready-made kits: the skills, connectors and role for one kind of work. Turn a stack on everywhere, or make an agent from it.",
                Foreground = B("Muted"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 12) });
            foreach (var stack in SkillStack.All)
            {
                var matched = stack.Match(items);
                var card = new DockPanel();
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(buttons, Dock.Right); card.Children.Add(buttons);
                var turnOn = new Button { Content = "Turn on everywhere", Style = (Style)FindResource("QuietButton"), Padding = new Thickness(10, 4, 10, 4), IsEnabled = matched.Length > 0 };
                turnOn.Click += (_, _) => { foreach (var s in matched) SetGlobal(s.Path, true); turnOn.Content = $"On · {matched.Length} skills"; Refresh(); };
                var makeAgent = new Button { Content = "Make an agent", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 4, 12, 4),
                    BorderBrush = B("Mint"), Foreground = B("Mint"), Background = Brushes.Transparent };
                makeAgent.Click += (_, _) =>
                {
                    var agent = new AgentProfile(Guid.NewGuid().ToString("N")[..12], stack.Name + " agent", AgentKit.Auto, Role: stack.Role,
                        Skills: matched.Select(s => s.Path).ToArray(), Connections: stack.Connectors.Where(c => Connectors.All.Any(x => x.Id == c)).ToArray());
                    SaveAgent(agent);
                    dialog.Close();
                    EditAgent(agentProfiles.First(a => a.Id == agent.Id));
                };
                buttons.Children.Add(turnOn); buttons.Children.Add(makeAgent);
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = stack.Name, FontSize = 15, FontWeight = FontWeights.SemiBold });
                text.Children.Add(new TextBlock { Text = stack.Blurb, Foreground = B("Muted"), FontSize = 12.5, Margin = new Thickness(0, 3, 0, 4), TextWrapping = TextWrapping.Wrap });
                var chips = new WrapPanel();
                foreach (var s in matched.Take(10)) chips.Children.Add(Chip(s.Name));
                if (matched.Length > 10) chips.Children.Add(Chip($"+{matched.Length - 10} more"));
                if (matched.Length == 0) chips.Children.Add(Chip("No matching skills installed yet"));
                foreach (var c in stack.Connectors) if (Connectors.All.FirstOrDefault(x => x.Id == c) is { } connector) chips.Children.Add(Chip("Connector · " + connector.Name));
                text.Children.Add(chips);
                card.Children.Add(text);
                stacksList.Children.Add(Card(card));
            }
        }

        Button Tab(string label, bool active) => new() { Content = label, Style = (Style)FindResource("QuietButton"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(6, 0, 0, 0),
            Foreground = active ? B("Text") : B("Muted"), FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal };
        var find = Tab("Find", true); var stacks = Tab("Stacks", false);
        void Show(bool stacksOn)
        {
            findView.Visibility = stacksOn ? Visibility.Collapsed : Visibility.Visible;
            stacksView.Visibility = stacksOn ? Visibility.Visible : Visibility.Collapsed;
            find.Foreground = stacksOn ? B("Muted") : B("Text"); stacks.Foreground = stacksOn ? B("Text") : B("Muted");
            find.FontWeight = stacksOn ? FontWeights.Normal : FontWeights.SemiBold; stacks.FontWeight = stacksOn ? FontWeights.SemiBold : FontWeights.Normal;
            if (stacksOn) RenderStacks(); else Refresh();
        }
        find.Click += (_, _) => Show(false); stacks.Click += (_, _) => Show(true);
        tabs.Children.Add(find); tabs.Children.Add(stacks);

        Refresh();
        dialog.Loaded += (_, _) => search.Focus();
        // Smoke audit: draw both tabs off-screen to PNG files instead of opening the window.
        if (Environment.GetEnvironmentVariable("AGENTDECK_SKILLS_PNG") is { Length: > 0 } png)
        {
            var content = (FrameworkElement)dialog.Content; dialog.Content = null;
            var frame = new Border { Background = B("Canvas"), Child = content, Width = 980, Height = 700 };
            void Save(string file)
            {
                frame.Measure(new Size(980, 700)); frame.Arrange(new Rect(0, 0, 980, 700)); frame.UpdateLayout();
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(980, 700, 96, 96, PixelFormats.Pbgra32); bmp.Render(frame);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var f = System.IO.File.Create(file); enc.Save(f);
            }
            search.Text = "edit a video"; Save(png);
            Show(true); Save(System.IO.Path.ChangeExtension(png, ".stacks.png"));
            return;
        }
        dialog.ShowDialog();
    }

    private void RefreshSkillsLabel() => SelectedSkillsText.Text = selectedSkills.Length == 0
        ? "" : "Skills · " + string.Join(", ", selectedSkills.Select(x => x.Name));
}
