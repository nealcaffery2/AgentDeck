using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

public partial class MainWindow : Window
{
    private const double ProjectsMinimumWidth = 200;
    private readonly DeckStore store;
    private readonly string data;
    private readonly List<Project> projects;
    private readonly List<Attachment> draft = [];
    private List<Entry> entries = [];
    private Settings settings;
    private Project? project;

    internal MainWindow(DeckStore store, string data)
    {
        this.store = store;
        this.data = data;
        settings = store.Load("settings", new Settings());
        // The name used to default to "Trevor Rice", and first-run setup saved it on every PC. Use this Windows account's name instead.
        // ponytail: name heuristic; anyone else named Trevor Rice keeps it.
        if (Environment.UserName is { Length: > 0 } account && (settings.UserName.Length == 0 || settings.UserName == "Trevor Rice" && !account.StartsWith("trev", StringComparison.OrdinalIgnoreCase)))
            settings = settings with { UserName = char.ToUpper(account[0]) + account[1..] };
        BrowserTool.Enabled = settings.BrowserAccess;
        BrowserDriver.Control = BrowserTool.Control = settings.BrowserControl;
        BrowserDriver.Open = OpenBrowserForAgentAsync;
        BrowserDriver.ListTabs = ListBrowserTabs;
        BrowserDriver.SwitchTab = SwitchBrowserTab;
        BrowserTool.VaultEntries = Vault.Load(store).Count;
        Vault.ReloadKeys(store);
        projects = store.Load<List<Project>>("projects", [new("general", "General", null, "General")]);
        InitializeComponent();
        VersionText.Text = BuildLabel;
        ProjectsColumn.MinWidth = ProjectsMinimumWidth;
        InitWorkspace();
        InitCompute();
        LoadConnectors();
        InitChat();
        StartTeam();
        InitComposer();
        StartUpdateWatch();
        InitializeRuntime();
        RunMode.ItemsSource = RunModes;
        RunMode.SelectedItem = RunModes.Contains(settings.PermissionMode) ? settings.PermissionMode : "Ask";
        LoadAgents();
        ProjectsList.ItemsSource = projects;
        ProjectsList.SelectedItem = projects.FirstOrDefault(p => p.Id == store.Load("selected-project", "general")) ?? projects[0];
        InitOverview();
        LoadNotify();
        RefreshSidebar();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyAppearance();
        UpdateHealth();
        StartSync();
        // Tour first, then setup, so setup starts from the theme picked in the tour. Skip setup this launch if the tour opened another drawer (Hermes).
        Dispatcher.BeginInvoke(() =>
        {
            if (!store.Load("tour-done", false)) ShowTour();
            if (!settings.SetupComplete && SettingsPanel.Visibility != Visibility.Visible) EditSettings(true);
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private void ProjectChanged(object sender, SelectionChangedEventArgs e)
    {
        if (keepingSelection || ProjectsList.SelectedItem is not Project selected)
            return;
        if (offeredWorker is { } previous && (previous.ProjectId != selected.Id || previous.Folder != selected.Team))
        {
            offeredWorker = null;
            try { TeamWorkers.Withdraw(previous.Folder, machine); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ShortError(ex)); }
        }
        project = selected;
        if (SidebarState.Unread.Remove(selected.Id)) ProjectsList.Items.Refresh();
        if (selected.Agents is { Length: > 0 } members && !members.Contains(ActiveAgent?.Id ?? "") && agentProfiles.FirstOrDefault(a => members.Contains(a.Id)) is { } member)
            AgentPick.SelectedItem = member.Name;
        ObjectiveTasks.Text = "";
        ProjectTitle.Text = selected.Name;
        RefreshChips();
        RefreshModeHint();
        ProjectDetail.Text = selected.Root is null ? selected.Profile : $"{selected.Profile}  ·  {selected.Root}";
        store.Save("selected-project", selected.Id);
        entries = store.Load<List<Entry>>($"entries:{selected.Id}", []);
        if (selected.Team is { Length: > 0 } shared) TeamChat.Merge(entries, TeamChat.ReadOthers(shared, machine));
        ApplyAppearance();
        RenderAll();
        selectedSkills = [];
        RefreshSkillsLabel();
        draft.Clear();
        Prompt.Clear();
        RefreshDraft();
        RefreshTool();
        if (entries.Count == 0 && Goal is null) AskGoal();
        _ = RefreshEnvironmentAsync();
    }

    private void AddProject(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a development project" };
        if (preparing || activeRun is not null || dialog.ShowDialog(this) != true)
            return;
        var root = dialog.FolderName;
        var added = projects.FirstOrDefault(p => string.Equals(p.Root, root, StringComparison.OrdinalIgnoreCase));
        if (added is null)
        {
            added = new Project(Guid.NewGuid().ToString("N"), Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar)), root, "General");
            added = added with { Agents = SuggestAgents(added) is { Length: > 0 } fit ? fit : null };
            projects.Add(added);
            store.Save("projects", projects);
            ProjectsList.Items.Refresh();
        }
        ProjectsList.SelectedItem = added;
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    // A borderless window maximizes past the screen edge by its resize border; pad it back in.
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        var max = WindowState == WindowState.Maximized;
        BorderThickness = max ? new Thickness(7) : new Thickness(0);
        MaxGlyph.Text = max ? "" : "";
    }

    private void ToggleProjects(object sender, RoutedEventArgs e)
    {
        ProjectsColumn.MinWidth = ProjectsPanel.Visibility == Visibility.Visible ? 0 : ProjectsMinimumWidth;
        TogglePanel(ProjectsColumn, ProjectsPanel, ProjectsSplitter, 264);
        FitWorkspace(((FrameworkElement)Content).ActualWidth);
    }
    internal void ToggleMonitor(object sender, RoutedEventArgs e)
    {
        TogglePanel(MonitorColumn, MonitorPanel, MonitorSplitter, 340);
        FitWorkspace(((FrameworkElement)Content).ActualWidth);
    }

    private static void TogglePanel(ColumnDefinition column, UIElement panel, UIElement splitter, double width)
    {
        var visible = panel.Visibility == Visibility.Visible;
        panel.Visibility = splitter.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (visible)
            panel.SetValue(FrameworkElement.TagProperty, column.Width.Value);
        column.Width = new GridLength(visible ? 0 : ((FrameworkElement)panel).Tag as double? ?? width);
    }

    private void ToggleToolbarPanel(object sender, RoutedEventArgs e)
    {
        var title = ((Button)sender).Tag as string ?? (string)((Button)sender).Content;
        if (SettingsPanel.Visibility == Visibility.Visible && SettingsTitle.Text == title)
        {
            CloseSettings(sender, e);
            return;
        }
        switch (title)
        {
            case "Connectors": ShowConnectors(sender, e); break;
            case "GitHub": ShowGitHub(sender, e); break;
            case "Settings": ShowSettings(sender, e); break;
        }
    }

    private void ShowSettings(object sender, RoutedEventArgs e) => EditSettings(false);

    private void EditSettings(bool setup)
    {
        SettingsTitle.Text = setup ? "Set up AgentDeck" : "Settings";
        var body = SettingsBody;
        body.Children.Clear();
        body.Children.Add(new TextBlock { Text = "Provider credentials stay with their installed CLI. Claude starts paused. Projects and conversations are stored on this PC.",
            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), FontSize = 12, LineHeight = 18, Margin = new Thickness(0, 0, 0, 8) });
        var codex = new CheckBox { Content = "Pause Codex", IsChecked = settings.CodexPaused };
        var claude = new CheckBox { Content = "Pause Claude Code", IsChecked = settings.ClaudePaused };
        var local = new CheckBox { Content = "Pause Ollama", IsChecked = settings.LocalPaused };
        var credits = new CheckBox { Content = new TextBlock { Text = "I confirmed usage credits are off in Claude Code", TextWrapping = TextWrapping.Wrap }, IsChecked = settings.ClaudeCreditsOff,
            ToolTip = "Check /usage in the Claude Code CLI before enabling AgentDeck runs." };
        var browser = new CheckBox { Content = new TextBlock { Text = "Let agents use my Chrome (Chrome asks before each connection)", TextWrapping = TextWrapping.Wrap },
            IsChecked = settings.BrowserAccess, ToolTip = "Turn on remote debugging once at chrome://inspect/#remote-debugging. Needs Node.js for npx." };
        var control = new CheckBox { Content = new TextBlock { Text = "Let agents control the browser (click, type, navigate in the Browser tab)", TextWrapping = TextWrapping.Wrap },
            IsChecked = settings.BrowserControl, ToolTip = "Separate from the Chrome toggle. Local models drive the Browser tab directly; Codex and Claude Code reach it on a local debugging port (restart AgentDeck after changing this)." };
        var llm = LlmSettings(out var applyLlm);
        var tour = new Button { Content = "Take the tour", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        tour.Click += (_, _) => ShowTour();
        body.Children.Add(tour);
        Section(body, "Agents", [codex, claude, credits, local, browser, control, .. llm]);
        var userName = new TextBox { Text = settings.UserName, Margin = new Thickness(0, 4, 0, 12), ToolTip = "Shown above every message you send, in personal and team projects." };
        var chosenTheme = Appearance.Themes.Contains(settings.Theme) ? settings.Theme : "AgentDeck";
        var themeGrid = new WrapPanel { Margin = new Thickness(0, 4, 0, 12) };
        void PaintThemes()
        {
            foreach (Border chip in themeGrid.Children) chip.BorderBrush = (string)chip.Tag == chosenTheme ? (Brush)FindResource("Mint") : (Brush)FindResource("Line");
        }
        foreach (var name in Appearance.Themes)
        {
            var colors = Appearance.Palette(name).Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
            var chip = new Border { Tag = name, Width = 104, Height = 56, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(colors[0]), ToolTip = name, SnapsToDevicePixels = true,
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0), Children = {
                    new TextBlock { Text = name, Foreground = new SolidColorBrush(colors[4]), FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = {
                        new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(colors[6]), Margin = new Thickness(0, 0, 4, 0) },
                        new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(colors[2]), BorderBrush = new SolidColorBrush(colors[3]), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0) },
                        new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(colors[1]), BorderBrush = new SolidColorBrush(colors[3]), BorderThickness = new Thickness(1) } } } } } };
            chip.MouseLeftButtonUp += (_, _) =>
            {
                // The drawer keeps its current look while the rest of the window previews, so its text stays readable.
                if (SettingsPanel.Background is not null && SettingsPanel.ReadLocalValue(Border.BackgroundProperty) is not Brush)
                { SettingsPanel.Background = (Brush)FindResource("Panel"); System.Windows.Documents.TextElement.SetForeground(SettingsPanel, (Brush)FindResource("Text")); SettingsClose.Foreground = (Brush)FindResource("Text"); }
                chosenTheme = name; PaintThemes(); Appearance.Apply(this, name, project?.Background);
            }; // live preview; Save keeps it, Close restores the saved theme
            themeGrid.Children.Add(chip);
        }
        PaintThemes();
        var userBubble = new ColorChoice(settings.UserBubble, Appearance.DefaultUserBubble, "Default blue");
        var agentBubble = new ColorChoice(settings.AgentBubble, "#2A2A2C", "Follow theme");
        Section(body, "You and appearance", new TextBlock { Text = "Your name" }, userName, new TextBlock { Text = "Color theme (click to preview, Save to keep)" }, themeGrid,
            new TextBlock { Text = "My message color" }, userBubble, new TextBlock { Text = "Agent message color" }, agentBubble,
            new TextBlock { Text = "Set a background picture per project: Project settings in the left panel.", Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        Section(body, "Notifications", NotifySettingsUi(out var readNotify));
        var devices = new Button { Content = "Manage devices and image generation…", Style = (Style)FindResource("QuietButton") };
        devices.Click += (_, _) => EditCompute();
        Section(body, "Devices and tools", devices);
        ComboBox Pick(object items, object? selected) => new() { ItemsSource = (System.Collections.IEnumerable)items, SelectedItem = selected,
            Style = (Style)FindResource("DeckComboBox"), Margin = new Thickness(0, 4, 0, 12) };
        var mode = Pick(Coordinator.Modes, settings.Mode);
        var manual = Pick(new[] { Agent.Codex, Agent.Claude, Agent.Ollama }, settings.ManualAgent);
        var model = Pick(roster.Models.Select(x => x.Label).Prepend("Automatic").ToArray(), roster.Models.FirstOrDefault(m => m.Id == settings.LocalModel || m.Name == settings.LocalModel)?.Label ?? "Automatic");
        var concurrency = Pick(new[] { 1, 2, 3 }, Math.Clamp(settings.ObjectiveConcurrency, 1, 3));
        var library = new TextBox { Text = settings.LibraryPath ?? "", Margin = new Thickness(0, 4, 0, 6), MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
        var browse = new Button { Content = "Choose folder…", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left };
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Library folder (an Obsidian vault works)" };
            if (dialog.ShowDialog(this) == true) library.Text = dialog.FolderName;
        };
        Section(body, "Library", new TextBlock { Text = "Markdown library folder", TextWrapping = TextWrapping.Wrap }, library,
            new TextBlock { Text = "Leave empty for AgentDeck's own. Point it at your Obsidian vault to share notes and MAIN.md across projects.", TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 0, 0, 8) }, browse);
        var style = Pick(Smart.OutputStyles, settings.OutputStyle);
        var jev = new CheckBox { Content = new TextBlock { Text = Smart.JevReady ? "Let Jev judge task difficulty (sends the first 4,000 characters of each prompt to TypeSafe)"
            : "Let Jev judge task difficulty (save a TYPESAFE_API_KEY under API keys first)", TextWrapping = TextWrapping.Wrap }, IsChecked = settings.JevRouting,
            ToolTip = "Used by Smart (Jev) and Token-max modes. Without it, built-in rules judge difficulty on this PC." };
        var autoSkills = new CheckBox { Content = new TextBlock { Text = "Use matching skills from Claude, Codex and shared folders automatically", TextWrapping = TextWrapping.Wrap },
            IsChecked = settings.AutoSkills, ToolTip = "Adds up to two portable skills whose description fits the task (one in Token-max). Skills that need their own tools or scripts stay manual." };
        Section(body, "Routing", new TextBlock { Text = "Routing mode" }, mode, new TextBlock { Text = "Agent for manual assignment" }, manual,
            new TextBlock { Text = "Ollama model" }, model, new TextBlock { Text = "Orchestrate parallel tasks" }, concurrency,
            new TextBlock { Text = "Answer length (Smart and Token-max modes)" }, style, jev, autoSkills);
        var notify = new CheckBox { Content = "Tell me when a newer AgentDeck build is ready", IsChecked = settings.UpdateNotify };
        var updateFolder = new TextBox { Text = settings.UpdateFolder, Margin = new Thickness(0, 4, 0, 8), ToolTip = "The AgentDeck source folder to look in. Empty finds it automatically from this app's own folder." };
        var updateStatus = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Text = $"Running AgentDeck {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}, built {File.GetLastWriteTime(RunningExe):MMM d, h:mm tt}." };
        var checkNow = new Button { Content = "Check now", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left };
        var restartNow = new Button { Content = "Refresh (restart AgentDeck)", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        checkNow.Click += (_, _) =>
        {
            settings = settings with { UpdateFolder = updateFolder.Text.Trim() };
            updateStatus.Text = CheckForUpdate(true) is { } newer ? $"Newer build found: {newer}" : "You are on the newest build this PC has.";
        };
        restartNow.Click += (_, _) => Relaunch(pendingUpdate ?? RunningExe);
        Section(body, "Updates", updateStatus, notify, new TextBlock { Text = "Look for builds in (optional)" }, updateFolder, checkNow, restartNow);
        // Saved logins: encrypted for this Windows user; agents get placeholders, never the password.
        var vaultList = new StackPanel();
        var vaultLabel = new TextBox { Margin = new Thickness(0, 4, 0, 8), ToolTip = "Name the agent uses, e.g. github" };
        var vaultSite = new TextBox { Margin = new Thickness(0, 4, 0, 8), ToolTip = "Site the login is for, e.g. github.com. Passwords are only filled on this site." };
        var vaultUser = new TextBox { Margin = new Thickness(0, 4, 0, 8) };
        var vaultPass = new PasswordBox { Margin = new Thickness(0, 4, 0, 8) };
        var vaultNote = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        void RefreshVault()
        {
            vaultList.Children.Clear();
            var entries = Vault.Load(store);
            BrowserTool.VaultEntries = entries.Count;
            foreach (var entry in entries)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var remove = new Button { Content = "Remove", Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(remove, Dock.Right);
                remove.Click += (_, _) => { Vault.Remove(store, entry.Label); RefreshVault(); };
                row.Children.Add(remove);
                row.Children.Add(new TextBlock { Text = $"{entry.Label} · {entry.Site} · {entry.Username}", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                vaultList.Children.Add(row);
            }
            if (entries.Count == 0) vaultList.Children.Add(new TextBlock { Text = "No saved logins.", Foreground = (Brush)FindResource("Muted") });
        }
        var vaultAdd = new Button { Content = "Save login" };
        vaultAdd.Click += (_, _) =>
        {
            try
            {
                Vault.Add(store, vaultLabel.Text, vaultSite.Text, vaultUser.Text, vaultPass.Password);
                vaultLabel.Clear(); vaultSite.Clear(); vaultUser.Clear(); vaultPass.Clear();
                vaultNote.Text = "Saved. Agents sign in with placeholders and never see the password.";
                RefreshVault();
            }
            catch (InvalidOperationException ex) { vaultNote.Text = ex.Message; }
        };
        RefreshVault();
        Section(body, "Saved logins", new TextBlock { Text = "Agents using Chrome sign in with a placeholder; AgentDeck fills the password only on the saved site and removes it from anything the model reads.",
            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), FontSize = 12 }, vaultList,
            new TextBlock { Text = "Label" }, vaultLabel, new TextBlock { Text = "Site" }, vaultSite, new TextBlock { Text = "Username or email" }, vaultUser,
            new TextBlock { Text = "Password" }, vaultPass, vaultAdd, vaultNote);
        // API keys: add one, or paste a whole .env file. Encrypted for this Windows user; Jev reads TYPESAFE_API_KEY from here.
        var keyList = new StackPanel();
        var keyName = new TextBox { Margin = new Thickness(0, 4, 0, 8), ToolTip = "For example TYPESAFE_API_KEY" };
        var keyValue = new PasswordBox { Margin = new Thickness(0, 4, 0, 8) };
        var keyBulk = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, MinHeight = 90, MaxHeight = 160, Margin = new Thickness(0, 4, 0, 8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12,
            ToolTip = "Paste lines like NAME=value, export NAME=value, or a JSON object. Existing names are replaced." };
        var keyNote = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        void RefreshKeys()
        {
            keyList.Children.Clear();
            foreach (var key in Vault.LoadKeys(store))
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var remove = new Button { Content = "Remove", Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(remove, Dock.Right);
                remove.Click += (_, _) => { Vault.RemoveKey(store, key.Name); RefreshKeys(); };
                row.Children.Add(remove);
                row.Children.Add(new TextBlock { Text = $"{key.Name} · {Vault.Mask(Vault.Key(key.Name) ?? "")}", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                keyList.Children.Add(row);
            }
            if (keyList.Children.Count == 0) keyList.Children.Add(new TextBlock { Text = "No saved keys.", Foreground = (Brush)FindResource("Muted") });
        }
        var keyAdd = new Button { Content = "Save key" };
        keyAdd.Click += (_, _) =>
        {
            try { Vault.SaveKey(store, keyName.Text, keyValue.Password); keyName.Clear(); keyValue.Clear(); keyNote.Text = "Saved."; RefreshKeys(); }
            catch (InvalidOperationException ex) { keyNote.Text = ex.Message; }
        };
        var keyImport = new Button { Content = "Import pasted keys", Margin = new Thickness(0, 0, 0, 0) };
        keyImport.Click += (_, _) =>
        {
            try
            {
                var (saved, skipped) = Vault.ImportEnv(store, keyBulk.Text);
                keyBulk.Clear();
                keyNote.Text = $"Imported {saved} key{(saved == 1 ? "" : "s")}{(skipped > 0 ? $", skipped {skipped} invalid" : "")}.";
                RefreshKeys();
            }
            catch (System.Text.Json.JsonException) { keyNote.Text = "That is not valid JSON or .env text."; }
        };
        RefreshKeys();
        Section(body, "API keys", new TextBlock { Text = "Stored encrypted for this Windows account. Jev uses TYPESAFE_API_KEY. Environment variables of the same name still work if no key is saved.",
            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), FontSize = 12 }, keyList,
            new TextBlock { Text = "Name" }, keyName, new TextBlock { Text = "Value" }, keyValue, keyAdd,
            new TextBlock { Text = "Bulk import (paste a .env file)", Margin = new Thickness(0, 12, 0, 0) }, keyBulk, keyImport, keyNote);
        var save = new Button { Content = setup ? "Finish setup" : "Save settings", Background = (Brush)FindResource("Mint"),
            Foreground = (Brush)FindResource("Canvas"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
        save.Click += (_, _) =>
        {
            settings = settings with { CodexPaused = codex.IsChecked == true, ClaudePaused = claude.IsChecked == true, ClaudeCreditsOff = credits.IsChecked == true,
                LocalPaused = local.IsChecked == true, BrowserAccess = browser.IsChecked == true, BrowserControl = control.IsChecked == true, SetupComplete = true, Mode = mode.SelectedItem as string ?? settings.Mode,
                ObjectiveConcurrency = concurrency.SelectedItem is int count ? count : settings.ObjectiveConcurrency,
                ManualAgent = manual.SelectedItem is Agent choice ? choice : settings.ManualAgent,
                OutputStyle = style.SelectedItem as string ?? settings.OutputStyle, JevRouting = jev.IsChecked == true, AutoSkills = autoSkills.IsChecked == true,
                UpdateNotify = notify.IsChecked == true, UpdateFolder = updateFolder.Text.Trim(),
                UserName = userName.Text.Trim().Length > 0 ? userName.Text.Trim() : settings.UserName, Theme = chosenTheme,
                UserBubble = userBubble.Text.Trim().Length == 0 || Appearance.Parse(userBubble.Text) is not null ? userBubble.Text.Trim() : settings.UserBubble,
                AgentBubble = agentBubble.Text.Trim().Length == 0 || Appearance.Parse(agentBubble.Text) is not null ? agentBubble.Text.Trim() : settings.AgentBubble,
                LocalModel = model.SelectedItem is string name ? name == "Automatic" ? null : roster.Models.FirstOrDefault(m => m.Label == name)?.Id ?? name : settings.LocalModel,
                LibraryPath = library.Text.Trim() is { Length: > 0 } path && Directory.Exists(path) ? path : null };
            settings = applyLlm(settings);
            this.notify = readNotify();
            store.Save("notify", this.notify);
            store.Save("settings", settings);
            BrowserTool.Enabled = settings.BrowserAccess;
            BrowserDriver.Control = BrowserTool.Control = settings.BrowserControl;
            ApplyAppearance();
            if (activeRun is null) RenderAll(); // re-rendering mid-run would detach the reply that is still streaming
            CheckForUpdate(false);
            CloseSettings(this, new RoutedEventArgs());
            UpdateHealth();
        };
        settingsSave = () => save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SettingsSave.Content = setup ? "Finish setup" : "Save"; SettingsSave.Visibility = Visibility.Visible; settingsSaveTitle = SettingsTitle.Text;
        // Sections in a sensible order: you and the look first, then agents and routing, then everything that connects or stores.
        string[] order = ["You and appearance", "Agents", "Routing", "Notifications", "Devices and tools", "Library", "Updates", "Saved logins", "API keys"];
        var pairs = new List<(string Title, UIElement Head, UIElement Card)>();
        for (var i = body.Children.Count - 1; i >= 1; i -= 2)
            if (body.Children[i - 1] is TextBlock head && body.Children[i] is Border card) pairs.Add((head.Text, head, card));
        if (pairs.Count == (body.Children.Count - 1) / 2)
        {
            var sorted = pairs.OrderBy(p => Array.IndexOf(order, p.Title) is var at and >= 0 ? at : 99).ToList();
            while (body.Children.Count > 1) body.Children.RemoveAt(1);
            foreach (var p in sorted) { body.Children.Add(p.Head); body.Children.Add(p.Card); }
        }
        SettingsPanel.Visibility = Visibility.Visible;
        Motion.SlideIn(SettingsPanel);
        codex.Focus();
    }

    private void Section(Panel body, string title, params UIElement[] items)
    {
        body.Children.Add(new TextBlock { Text = title, Foreground = (Brush)FindResource("Muted"), FontSize = 13, Margin = new Thickness(4, 12, 0, 8) });
        var stack = new StackPanel();
        foreach (var item in items)
            stack.Children.Add(item);
        body.Children.Add(new Border { Child = stack, Background = (Brush)FindResource("Canvas"), BorderBrush = (Brush)FindResource("Line"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 8) });
    }

    private Action? settingsSave;
    private string? settingsSaveTitle;
    private void SaveSettingsClick(object sender, RoutedEventArgs e) => settingsSave?.Invoke();

    private void CloseSettings(object sender, RoutedEventArgs e)
    {
        SettingsPanel.Visibility = Visibility.Collapsed;
        SettingsSave.Visibility = Visibility.Collapsed;
        SettingsPanel.SetResourceReference(Border.BackgroundProperty, "Panel");
        SettingsPanel.ClearValue(System.Windows.Documents.TextElement.ForegroundProperty); SettingsClose.ClearValue(Control.ForegroundProperty);
        ApplyAppearance(); // drops an unsaved theme preview
    }

    private void SettingsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        CloseSettings(sender, e);
        e.Handled = true;
    }

    private void RefreshHealth(object sender, RoutedEventArgs e) => UpdateHealth();

    private static string HealthText(string label, string command, bool paused) =>
        $"{label} · {(paused ? "Paused" : ToolPath.Find(command) is null ? "CLI missing" : "CLI found")}";

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Attach files" };
        if (dialog.ShowDialog(this) == true)
            ImportFiles(dialog.FileNames);
    }

    private void DragAttachment(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        DropOverlay.Visibility = agentMarkdownTarget?.IsDescendantOf(SettingsBody) == true && SettingsPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void DragLeft(object sender, DragEventArgs e)
    {
        var point = e.GetPosition(this);
        if (point.X <= 0 || point.Y <= 0 || point.X >= ActualWidth || point.Y >= ActualHeight)
            DropOverlay.Visibility = Visibility.Collapsed;
    }

    private void DropAttachment(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;
        if (!ImportAgentDrop(paths)) ImportFiles(paths);
        e.Handled = true;
    }

    private void ImportFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                draft.Add(Media.Import(path, data));
                ComposerStatus.Text = "";
            }
            catch (Exception ex) { ComposerStatus.Text = ex.Message; break; }
        }
        RefreshDraft();
    }

    private void PasteImage(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.GetImage() is not BitmapSource image)
            {
                ComposerStatus.Text = "Copy an image or use Win+Shift+S to capture a screenshot, then paste it here.";
                return;
            }
            draft.Add(Media.ImportClipboard(image, data));
            ComposerStatus.Text = "";
            RefreshDraft();
        }
        catch (Exception ex) { ComposerStatus.Text = ex.Message; }
    }

    private void PromptKeyDown(object sender, KeyEventArgs e)
    {
        if (SuggestKey(e))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Clipboard.ContainsImage())
        {
            e.Handled = true;
            PasteImage(sender, e);
        }
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            Submit(sender, e);
        }
    }

    private void RefreshDraft()
    {
        DraftAttachments.Children.Clear();
        foreach (var attachment in draft)
        {
            var remove = new Button { Content = "×", ToolTip = $"Remove {attachment.Name}", Style = (Style)FindResource("RemoveBadge"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, -2, 0) };
            System.Windows.Automation.AutomationProperties.SetName(remove, $"Remove {attachment.Name}");
            remove.Click += (_, _) => { draft.Remove(attachment); RefreshDraft(); };
            DraftAttachments.Children.Add(new Grid { Children = { AttachmentButton(attachment), remove } });
        }
    }

    private Button AttachmentButton(Attachment attachment)
    {
        var media = attachment.IsImage || attachment.IsVideo;
        var label = new StackPanel { Orientation = media ? Orientation.Vertical : Orientation.Horizontal };
        var image = new Image { Stretch = Stretch.Uniform };
        var placeholder = new TextBlock { Text = "Loading preview…", Foreground = (Brush)FindResource("Muted"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (media)
        {
            var preview = new Grid { Height = 128, Background = (Brush)FindResource("Canvas"), Margin = new Thickness(0, 0, 0, 8) };
            preview.Children.Add(image); preview.Children.Add(placeholder);
            if (attachment.IsVideo)
                preview.Children.Add(new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(22), Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L0,16 L13,8 Z"), Fill = (Brush)FindResource("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) } });
            label.Children.Add(preview);
        }
        else label.Children.Add(new Border { Width = 32, Height = 36, CornerRadius = new CornerRadius(8), Background = (Brush)FindResource("Line"), Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock { Text = "FILE", FontSize = 11, Foreground = (Brush)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = attachment.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        name.Children.Add(new TextBlock { Text = attachment.Detail, Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        label.Children.Add(name);
        var button = new Button { Content = label, Tag = attachment, ToolTip = attachment.Name, MaxWidth = Math.Min(280, BubbleText), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 8, 8, 0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(button, attachment.Name);
        if (media)
        {
            var started = false;
            button.Loaded += async (_, _) =>
            {
                if (started) return;
                started = true;
                image.Source = await Media.ThumbnailAsync(attachment);
                placeholder.Text = "Preview unavailable";
                placeholder.Visibility = image.Source is null ? Visibility.Visible : Visibility.Collapsed;
            };
        }
        if (attachment.IsImage)
            button.Click += (_, _) => ShowImages([attachment]);
        else if (attachment.IsVideo)
            button.Click += (_, _) => Media.PreviewVideo(this, attachment);
        else
            button.Click += (_, _) =>
            {
                try { Process.Start("explorer.exe", $"/select,\"{attachment.Path}\""); }
                catch (Exception ex) { ComposerStatus.Text = ex.Message; }
            };
        return button;
    }

    private void CompareImages(object sender, RoutedEventArgs e)
    {
        var images = draft.Where(a => a.IsImage).Concat(entries.AsEnumerable().Reverse().SelectMany(x => x.Attachments).Where(a => a.IsImage))
            .DistinctBy(a => a.Path).Take(2).ToArray();
        if (images.Length != 2)
            ComposerStatus.Text = "Attach two images to compare them.";
        else
            ShowImages(images);
    }

    private void ShowImages(Attachment[] attachments)
    {
        try { Media.Preview(this, attachments); }
        catch (Exception ex) { ComposerStatus.Text = ex.Message; }
    }

    private void AddEntry(Entry entry)
    {
        if (project is null)
            return;
        entry = Stamp(entry);
        entries.Add(entry);
        SaveEntries();
        RenderEntry(entry);
        Motion.Enter(Conversation.Children[^1]);
        ConversationScroll.ScrollToEnd();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\[([^\]\r\n]{1,200})\]\((https?://[^\s)]+)\)|(?<![(\[])\bhttps?://[^\s<>()\]]+")]
    private static partial System.Text.RegularExpressions.Regex Links();

    [System.Text.RegularExpressions.GeneratedRegex(@"```([\w+#.-]*)[^\n]*\n([\s\S]*?)```")]
    private static partial System.Text.RegularExpressions.Regex CodeBlocks();

    [System.Text.RegularExpressions.GeneratedRegex(@"!\[([^\]\r\n]{0,200})\]\(([^)\s]+)\)")]
    private static partial System.Text.RegularExpressions.Regex Images();

    [System.Text.RegularExpressions.GeneratedRegex(@"```question[^\n]*\n([\s\S]*?)```")]
    private static partial System.Text.RegularExpressions.Regex Questions();

    internal sealed record Question(string Text, string[] Options, bool Multi);

    [System.Text.RegularExpressions.GeneratedRegex(@"```powershell-admin[^\n]*\n([\s\S]*?)```")]
    private static partial System.Text.RegularExpressions.Regex AdminBlocks();

    [System.Text.RegularExpressions.GeneratedRegex(@"```tasks[^\n]*\n([\s\S]*?)```")]
    private static partial System.Text.RegularExpressions.Regex TaskBlocks();

    // The answer stays readable; thinking, code, sources and images go into collapsible sections under it.
    private void ShowAnswer(TextBox content, string raw)
    {
        var plan = ReadPlan(raw);
        if (plan is not null) raw = "";
        var code = new List<(string Language, string Body)>();
        var images = new List<(string Alt, Uri Source)>();
        var sources = new List<(string Title, Uri Url)>();
        Question? question = null;
        var admin = new List<string>();
        (string Text, string Status)[]? tasks = null;
        var answer = TaskBlocks().Replace(MemoryBlocks().Replace(TextSafety.Answer(raw), ""), match =>
        {
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(match.Groups[1].Value);
                tasks = json.RootElement.EnumerateArray().Take(20)
                    .Select(x => (x.GetProperty("text").GetString() ?? "", x.TryGetProperty("status", out var s) ? s.GetString() ?? "pending" : "pending")).ToArray();
                return "";
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return match.Value; }
        });
        answer = AdminBlocks().Replace(answer, match =>
        {
            admin.Add(match.Groups[1].Value.Trim());
            return "";
        });
        var text = Questions().Replace(answer, match =>
        {
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(match.Groups[1].Value);
                var root = json.RootElement;
                var options = root.TryGetProperty("options", out var list) && list.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? list.EnumerateArray().Select(x => x.GetString()).OfType<string>().Where(x => x.Length > 0).Take(6).ToArray() : [];
                question = new(root.GetProperty("question").GetString() ?? "", options, root.TryGetProperty("multi", out var multi) && multi.ValueKind == System.Text.Json.JsonValueKind.True);
                return "";
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return match.Value; }
        }).TrimEnd();
        text = CodeBlocks().Replace(text, match =>
        {
            code.Add((match.Groups[1].Value, match.Groups[2].Value.TrimEnd()));
            return $"[code {code.Count}]";
        });
        text = Images().Replace(text, match =>
        {
            var source = match.Groups[2].Value;
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "file"))
                return match.Value;
            images.Add((match.Groups[1].Value, uri));
            return $"[image {images.Count}]";
        });
        content.Text = Links().Replace(text, match =>
        {
            var url = match.Groups[2].Success ? match.Groups[2].Value : match.Value.TrimEnd('.', ',', ';', ':');
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return match.Value;
            var label = match.Groups[1].Success ? match.Groups[1].Value : uri.Host.Replace("www.", "");
            var index = sources.FindIndex(x => x.Url == uri);
            if (index < 0)
            {
                sources.Add((label, uri));
                index = sources.Count - 1;
            }
            return match.Groups[2].Success ? $"{label} [{index + 1}]" : $"{label} [{index + 1}]{match.Value[url.Length..]}";
        });
        content.Visibility = Visibility.Collapsed; // the TextBox keeps the plain text; the rich view below shows it formatted
        if (content.Tag is RichTextBox rich)
        {
            rich.Document = Markdown.Render(content.Text, (Brush)FindResource("Control"));
            rich.Visibility = content.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        var card = (Panel)content.Parent;
        foreach (var old in card.Children.OfType<FrameworkElement>().Where(x => x.Tag as string == "work-plan").ToArray()) card.Children.Remove(old);
        if (plan is not null) card.Children.Add(WorkPlanCard(plan));
        var open = card.Children.OfType<FrameworkElement>().Where(x => x.Tag as string == "details").SelectMany(x => ((Panel)x).Children.OfType<FrameworkElement>())
            .Where(x => x.Visibility == Visibility.Visible && x.Tag is string).Select(x => (string)x.Tag).ToHashSet();
        foreach (var old in card.Children.OfType<FrameworkElement>().Where(x => x.Tag as string == "details").ToArray())
            card.Children.Remove(old);
        var details = new StackPanel { Tag = "details", Margin = new Thickness(0, content.Text.Length > 0 ? 10 : 0, 0, 0) };

        if (TextSafety.Thinking(raw) is { Length: > 0 } thinking)
            AddSection(details, "thinking", "Thinking", $"{thinking.Split(' ', '\n').Length} words", open,
                new TextBox { Text = thinking, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = (Brush)FindResource("Muted"),
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        for (var i = 0; i < code.Count; i++)
        {
            var (language, body) = code[i];
            AddSection(details, $"code{i}", $"Code {i + 1}", $"{(language.Length > 0 ? language + " · " : "")}{body.Split('\n').Length} line{(body.Contains('\n') ? "s" : "")}", open,
                new TextBox { Text = body, IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(12, 10, 12, 10),
                    Background = (Brush)FindResource("Canvas"), BorderThickness = new Thickness(0), MaxHeight = 360,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }
        if (sources.Count > 0)
        {
            var list = new StackPanel();
            for (var i = 0; i < sources.Count; i++)
                list.Children.Add(SourceRow(i + 1, sources[i].Title, sources[i].Url));
            AddSection(details, "sources", "Sources", sources.Count.ToString(), open, list);
        }
        if (images.Count > 0)
        {
            var strip = new WrapPanel();
            foreach (var (alt, source) in images)
            {
                var picture = new BitmapImage();
                try
                {
                    picture.BeginInit();
                    picture.UriSource = source;
                    picture.DecodePixelWidth = 480;
                    picture.CacheOption = BitmapCacheOption.OnLoad;
                    picture.EndInit();
                }
                // A reply can point at a local picture that is missing or is not an image. Skip it; the saved chat must still open.
                catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or System.Net.WebException) { continue; }
                var image = new Image { Source = picture, MaxHeight = 220, MaxWidth = 320, Stretch = Stretch.Uniform, ToolTip = alt.Length > 0 ? alt : source.ToString() };
                System.Windows.Automation.AutomationProperties.SetName(image, alt.Length > 0 ? alt : "Image");
                strip.Children.Add(new Border { Child = image, CornerRadius = new CornerRadius(8), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 8) });
            }
            AddSection(details, "images", "Images", images.Count.ToString(), open, strip);
        }
        if (details.Children.Count > 0)
            card.Children.Add(details);
        foreach (var old in card.Children.OfType<FrameworkElement>().Where(x => x.Tag as string == "question").ToArray())
            card.Children.Remove(old);
        if (question is { Text.Length: > 0 })
            card.Children.Add(QuestionCard(question));
        foreach (var old in card.Children.OfType<FrameworkElement>().Where(x => x.Tag as string is "admin" or "tasks").ToArray())
            card.Children.Remove(old);
        if (tasks is { Length: > 0 })
            card.Children.Insert(card.Children.IndexOf((UIElement?)(content.Tag as RichTextBox) ?? content) + 1, TaskList(tasks));
        foreach (var command in admin.Where(x => x.Length > 0))
            card.Children.Add(AdminCard(command));
        AddFileCards(card, raw);
    }

    private Border TaskList((string Text, string Status)[] tasks)
    {
        var list = new StackPanel();
        foreach (var (text, status) in tasks)
        {
            var done = status.Equals("done", StringComparison.OrdinalIgnoreCase) || status.Equals("completed", StringComparison.OrdinalIgnoreCase);
            var active = status.Equals("active", StringComparison.OrdinalIgnoreCase) || status.Equals("in_progress", StringComparison.OrdinalIgnoreCase);
            var line = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            FrameworkElement icon;
            if (done)
                icon = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 1,6 L 5,10 13,2"), Stroke = (Brush)FindResource("Mint"), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 14, Height = 12 };
            else if (active)
            {
                var ring = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Stroke = (Brush)FindResource("Mint"), StrokeThickness = 1.8, StrokeDashArray = [5, 3], RenderTransformOrigin = new Point(0.5, 0.5) };
                var spin = new RotateTransform();
                ring.RenderTransform = spin;
                if (SystemParameters.ClientAreaAnimation)
                    spin.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
                icon = ring;
            }
            else
                icon = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Stroke = (Brush)FindResource("Muted"), StrokeThickness = 1.2, StrokeDashArray = [2, 2.4] };
            icon.Margin = new Thickness(0, 3, 12, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(icon, Dock.Left);
            line.Children.Add(icon);
            line.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                Foreground = (Brush)FindResource(done || !active ? "Muted" : "Text"), TextDecorations = done ? TextDecorations.Strikethrough : null });
            System.Windows.Automation.AutomationProperties.SetName(line, $"{(done ? "Done" : active ? "In progress" : "Pending")}: {text}");
            list.Children.Add(line);
        }
        return new Border { Tag = "tasks", Child = list, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(14),
            Background = (Brush)FindResource("Canvas"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1) };
    }

    // Admin commands never run on their own: the user reads the exact script, clicks, and approves Windows UAC.
    private Border AdminCard(string command)
    {
        var body = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M 7,0 L 14,3 14,8 C 14,12 11,15 7,16 C 3,15 0,12 0,8 L 0,3 Z"), Stroke = (Brush)FindResource("Mint"), StrokeThickness = 1.4, Width = 14, Height = 16, Margin = new Thickness(0, 0, 10, 0) });
        head.Children.Add(new TextBlock { Text = "Administrator command", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(head);
        body.Children.Add(new TextBox { Text = command, IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(12, 10, 12, 10),
            Background = (Brush)FindResource("Canvas"), BorderThickness = new Thickness(0), MaxHeight = 260, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        body.Children.Add(new TextBlock { Text = "Runs in an elevated PowerShell only after you approve the Windows prompt. Read it first.", Foreground = (Brush)FindResource("Muted"),
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) });
        var status = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var run = new Button { Content = "Run as administrator", BorderBrush = (Brush)FindResource("Mint"), Foreground = (Brush)FindResource("Mint"), Background = Brushes.Transparent, Margin = new Thickness(0) };
        var output = new TextBox { IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(12, 10, 12, 10), Visibility = Visibility.Collapsed,
            Background = (Brush)FindResource("Canvas"), BorderThickness = new Thickness(0), MaxHeight = 260, Margin = new Thickness(0, 10, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var share = new Button { Content = "Send output to agent", Style = (Style)FindResource("QuietButton"), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(run);
        actions.Children.Add(status);
        body.Children.Add(actions);
        body.Children.Add(output);
        body.Children.Add(share);
        var exitCode = 0;
        run.Click += async (_, _) =>
        {
            run.IsEnabled = false;
            status.Text = "Waiting for Windows approval…";
            try
            {
                (exitCode, var text) = await AdminShell.RunAsync(command, Path.Combine(data, "admin"));
                output.Text = text.Length > 0 ? text : "(no output)";
                output.Visibility = share.Visibility = Visibility.Visible;
                status.Text = exitCode == 0 ? "Finished" : $"Finished with exit code {exitCode}";
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { status.Text = "Cancelled at the Windows prompt"; }
            catch (Exception ex) { status.Text = ex.Message; }
            run.IsEnabled = true;
        };
        share.Click += (_, _) =>
        {
            Prompt.Text = $"Output of the administrator command (exit code {exitCode}):\n```\n{TextSafety.Clean(output.Text)}\n```";
            Prompt.Focus();
            Prompt.CaretIndex = Prompt.Text.Length;
        };
        return new Border { Tag = "admin", Child = body, MinWidth = 380, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(14),
            BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), Background = (Brush)FindResource("Control") };
    }

    private Border QuestionCard(Question question)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = question.Text, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var fresh = new CheckBox { Content = "Fresh context (skip chat history)", FontSize = 12, Margin = new Thickness(0, 8, 0, 0),
            ToolTip = "Send only the question and your answer, without earlier messages, so the agent is not steered by them." };
        var picked = new List<CheckBox>();
        void Send(string answer)
        {
            if (answer.Trim().Length == 0) return;
            AnswerQuestion(question.Text, answer.Trim(), fresh.IsChecked == true);
        }
        foreach (var option in question.Options)
        {
            if (question.Multi)
            {
                var box = new CheckBox { Content = new TextBlock { Text = option, TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 6) };
                picked.Add(box);
                body.Children.Add(box);
                continue;
            }
            var choice = new Button { Content = new TextBlock { Text = option, TextWrapping = TextWrapping.Wrap }, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 0, 6), Background = (Brush)FindResource("Canvas"), MinHeight = 36 };
            System.Windows.Automation.AutomationProperties.SetName(choice, option);
            choice.Click += (_, _) => Send(option);
            body.Children.Add(choice);
        }
        var own = new TextBox { MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0), TextWrapping = TextWrapping.Wrap,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        var field = new Border { CornerRadius = new CornerRadius(18), Background = (Brush)FindResource("Canvas"), BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1) };
        own.GotKeyboardFocus += (_, _) => field.BorderBrush = (Brush)FindResource("Mint");
        own.LostKeyboardFocus += (_, _) => field.BorderBrush = (Brush)FindResource("Line");
        System.Windows.Automation.AutomationProperties.SetName(own, "Your own answer");
        var hint = new TextBlock { Text = question.Multi ? "Anything to add? (optional)" : "Or type your own answer…", Foreground = (Brush)FindResource("Muted"),
            Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        void Hint() => hint.Visibility = own.Text.Length == 0 && !own.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        own.TextChanged += (_, _) => Hint();
        own.GotKeyboardFocus += (_, _) => Hint();
        own.LostKeyboardFocus += (_, _) => Hint();
        var send = new Button { Style = (Style)FindResource("SendButton"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "Send answer" };
        System.Windows.Automation.AutomationProperties.SetName(send, "Send answer");
        string Compose() => string.Join("; ", picked.Where(x => x.IsChecked == true).Select(x => ((TextBlock)x.Content).Text).Append(own.Text.Trim()).Where(x => x.Length > 0));
        send.Click += (_, _) => Send(Compose());
        own.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
            e.Handled = true;
            Send(Compose());
        };
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(send, Dock.Right);
        row.Children.Add(send);
        field.Child = new Grid { Children = { own, hint } };
        row.Children.Add(field);
        body.Children.Add(row);
        body.Children.Add(fresh);
        return new Border { Tag = "question", Child = body, MinWidth = 380, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(14),
            BorderBrush = (Brush)FindResource("Mint"), BorderThickness = new Thickness(1), Background = (Brush)FindResource("Control") };
    }

    private void AddSection(Panel details, string key, string title, string summary, HashSet<string> open, UIElement body)
    {
        var holder = new Border { Child = body, Tag = key, Margin = new Thickness(22, 4, 0, 8), Visibility = open.Contains(key) ? Visibility.Visible : Visibility.Collapsed };
        var chevron = new TextBlock { Text = holder.Visibility == Visibility.Visible ? "⌄" : "›", Width = 14, Foreground = (Brush)FindResource("Muted"), FontSize = 13 };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(chevron);
        header.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = (Brush)FindResource("Text") });
        header.Children.Add(new TextBlock { Text = summary, FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(8, 1, 0, 0) });
        var toggle = new Button { Content = header, Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(4, 4, 8, 4), MinHeight = 28, Margin = new Thickness(0) };
        System.Windows.Automation.AutomationProperties.SetName(toggle, $"{title}, {summary}");
        toggle.Click += (_, _) =>
        {
            holder.Visibility = holder.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            chevron.Text = holder.Visibility == Visibility.Visible ? "⌄" : "›";
        };
        details.Children.Add(toggle);
        details.Children.Add(holder);
    }

    private Button SourceRow(int number, string title, Uri url)
    {
        var line = new DockPanel();
        line.Children.Add(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = (Brush)FindResource("Control"), Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock { Text = number.ToString(), FontSize = 11, Foreground = (Brush)FindResource("Mint"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, FontSize = 13 });
        text.Children.Add(new TextBlock { Text = (url.Host.Replace("www.", "") + url.AbsolutePath).TrimEnd('/'), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("Muted"), FontSize = 12 });
        line.Children.Add(text);
        var row = new Button { Content = line, Style = (Style)FindResource("QuietButton"), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 6, 10, 6), ToolTip = url.AbsoluteUri };
        System.Windows.Automation.AutomationProperties.SetName(row, $"Open source {number}: {title}");
        row.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { ComposerStatus.Text = ex.Message; }
        };
        return row;
    }

    // A reply bubble stays hidden until it has answer text; the thinking indicator covers the wait.
    private void ShowWhenText(TextBox content)
    {
        var card = (Panel)content.Parent;
        var empty = content.Text.Length == 0 && card.Children.Count == 3 && ((Panel)card.Children[2]).Children.Count == 0;
        ((UIElement)((FrameworkElement)card.Parent).Parent).Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (empty) return;
        if (content.Tag is RichTextBox { Visibility: Visibility.Visible } rich) HugRich(rich);
        else Hug(content);
    }

    private void HugRich(RichTextBox rich)
    {
        // Only plain paragraphs shrink; lists, tables and code keep the full width they need.
        if (!rich.Document.Blocks.All(b => b is System.Windows.Documents.Paragraph)) { rich.ClearValue(FrameworkElement.WidthProperty); return; }
        var plain = new System.Windows.Documents.TextRange(rich.Document.ContentStart, rich.Document.ContentEnd).Text.Trim();
        if (plain.Length == 0) return;
        var text = Measured(plain, rich, FontWeights.SemiBold);
        rich.Document.PageWidth = double.NaN;
        rich.Document.PagePadding = new Thickness(0);
        rich.Width = Math.Min(BubbleText, Math.Ceiling(text.Width) + 12);
        rich.HorizontalAlignment = HorizontalAlignment.Left;
    }

    // A short message gets a short bubble: the text box is sized to its wrapped text instead of stretching to the maximum width.
    private void Hug(TextBox content)
    {
        if (content.Text.Length == 0) return;
        content.Width = Math.Min(BubbleText, Math.Ceiling(Measured(content.Text, content, content.FontWeight).Width) + 12);
        content.HorizontalAlignment = HorizontalAlignment.Left;
    }

    // Measures the way the screen draws: the app uses Display text formatting, whose pixel-snapped glyphs are wider than the default
    // Ideal mode, so an Ideal measurement came up short and "hello" wrapped as "hell" + "o".
    private FormattedText Measured(string text, Control box, FontWeight weight) => new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(box.FontFamily, box.FontStyle, weight, box.FontStretch), box.FontSize, Brushes.Black, null, TextOptions.GetTextFormattingMode(box),
        VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = BubbleText };

    internal const double ChatSize = 15;   // one size and one font for every message
    private double bubbleMax = 520;
    private double BubbleText => Math.Max(40, bubbleMax - 34);

    private TextBox RenderEntry(Entry entry)
    {
        WelcomePanel.Visibility = Visibility.Collapsed;
        var human = entry.Author == "You";
        var mine = human && (entry.Sender is null || entry.Sender == settings.UserName);
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        if (human)
            row.Children.Add(new TextBlock { Text = Header(entry with { Sender = entry.Sender ?? settings.UserName }), Foreground = (Brush)FindResource("Muted"), FontSize = 12, Margin = new Thickness(14, 0, 14, 6),
                HorizontalAlignment = row.HorizontalAlignment });
        else
            row.Children.Add(new TextBlock { Text = DisplayAuthor(entry.Author), Foreground = (Brush)FindResource("Muted"), FontSize = 12, MaxWidth = bubbleMax, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 0, 6) });
        var card = new StackPanel();
        var content = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = ChatSize,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) };
        TextBlock.SetLineHeight(content, ChatSize * 1.5);
        // iPhone-style contrast: my messages are a solid color with readable text, everyone else's sit on the neutral panel color.
        var bubble = mine ? new SolidColorBrush(Appearance.UserBubble(settings)) : Appearance.Parse(settings.AgentBubble) is { } own ? new SolidColorBrush(own) : (Brush)FindResource("Control");
        if (bubble is SolidColorBrush solid) content.Foreground = mine || Appearance.Parse(settings.AgentBubble) is not null ? Appearance.ReadableOn(solid.Color) : (Brush)FindResource("Text");
        card.Children.Add(content);
        var rich = new RichTextBox { IsReadOnly = true, IsDocumentEnabled = true, FontSize = ChatSize, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            Padding = new Thickness(0), Foreground = (Brush)FindResource("Text"), Visibility = Visibility.Collapsed, Focusable = true };
        System.Windows.Documents.Block.SetLineHeight(rich, ChatSize * 1.5);
        content.Tag = rich;
        card.Children.Add(rich);
        var files = new WrapPanel();
        foreach (var attachment in entry.Attachments)
            files.Children.Add(AttachmentButton(attachment));
        card.Children.Add(files);
        var bubbleBox = new Border { Child = card, Tag = content, MaxWidth = bubbleMax, Padding = new Thickness(16, 12, 16, 12),
            Background = bubble, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(mine || Appearance.Parse(settings.AgentBubble) is not null ? 0 : 1),
            CornerRadius = new CornerRadius(mine ? 22 : 18), HorizontalAlignment = row.HorizontalAlignment };
        // Copy, reply and the rest sit under the bubble and appear on hover or keyboard focus.
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = row.HorizontalAlignment, Margin = new Thickness(8, 2, 8, 0), Opacity = 0 };
        actions.Children.Add(MessageActions(entry));
        if (entry.At is { } sentAt) actions.Children.Add(new TextBlock { Text = Ago(sentAt), Foreground = (Brush)FindResource("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) });
        if (!mine) actions.Children.Add(EntryToolbar(row, entry, content));
        var line = new StackPanel { HorizontalAlignment = row.HorizontalAlignment };
        line.Children.Add(bubbleBox); line.Children.Add(actions);
        // Hover anywhere on a message to see exactly when it was sent, like Claude.
        if (entry.At is { } at) System.Windows.Controls.ToolTipService.SetToolTip(bubbleBox, at.ToLocalTime().ToString("MMM d, yyyy, h:mm tt"));
        row.Children.Add(line);
        void Show() => actions.Opacity = row.IsMouseOver || row.IsKeyboardFocusWithin ? 1 : 0;
        row.MouseEnter += (_, _) => Show();
        row.MouseLeave += (_, _) => Show();
        row.IsKeyboardFocusWithinChanged += (_, _) => Show();
        Conversation.Children.Add(row);
        ShowAnswer(content, entry.Text);
        ShowWhenText(content);
        return content;
    }

    // "Trevor Rice · 8:32 AM", with the day added when it was not today.
    internal static string Header(Entry entry)
    {
        var name = entry.Sender ?? "You";
        if (entry.At is not { } at) return name;
        var local = at.ToLocalTime();
        return $"{name} · {(local.Date == DateTime.Today ? "" : local.ToString("MMM d") + ", ")}{local:h:mm tt}";
    }

    private System.Speech.Synthesis.SpeechSynthesizer? speech;

    // Appears under an agent reply on hover or keyboard focus: copy, run again, pin, read aloud, quote into the composer, and when it was sent.
    private StackPanel EntryToolbar(StackPanel row, Entry entry, TextBox content)
    {
        var current = entry;
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        Button Tool(string path, string tip, Action act, bool active = false) => ActionButton(path, tip, act, active);
        string Text() => content.Text.Length > 0 ? content.Text : current.Text;
        bar.Children.Add(Tool("M4,12 A8,8 0 0 1 18,6 M18,2 V6 H14 M20,12 A8,8 0 0 1 6,18 M6,22 V18 H10", "Run this prompt again", () =>
        {
            var index = entries.FindIndex(e => ReferenceEquals(e, current) || e == current);
            var asked = entries.Take(Math.Max(index, 0)).LastOrDefault(e => e.Author == "You");
            if (asked is null || activeRun is not null) { ComposerStatus.Text = activeRun is not null ? "A run is already in progress." : "No earlier prompt to run again."; return; }
            Prompt.Text = asked.Text;
            Submit(this, new RoutedEventArgs());
        }));
        Button? pin = null;
        void PinIcon() => pin!.Content = Tool("M12,16 V22 M8,3 H16 L15,10 L18,13 H6 L9,10 Z", "", () => { }, current.Pinned).Content;
        pin = Tool("M12,16 V22 M8,3 H16 L15,10 L18,13 H6 L9,10 Z", "Pin or unpin", () =>
        {
            var index = entries.FindIndex(e => e == current);
            if (index < 0 || project is null) return;
            current = current with { Pinned = !current.Pinned };
            entries[index] = current;
            SaveEntries();
            PinIcon();
        }, current.Pinned);
        bar.Children.Add(pin);
        bar.Children.Add(Tool("M4,9 H8 L13,5 V19 L8,15 H4 Z M16,9 A4,4 0 0 1 16,15 M18.5,6 A8,8 0 0 1 18.5,18", "Read aloud (click again to stop)", () =>
        {
            if (speech is { State: System.Speech.Synthesis.SynthesizerState.Speaking }) { speech.SpeakAsyncCancelAll(); return; }
            try { (speech ??= new()).SpeakAsync(Smart.Compact(Text(), false)); }
            catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException) { ComposerStatus.Text = "No Windows voice is available."; }
        }));
        return bar;
    }

    internal static string Ago(DateTimeOffset? at)
    {
        if (at is not { } time) return "";
        var age = DateTimeOffset.Now - time;
        return age.TotalSeconds < 60 ? "Just now" : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} min ago" : age.TotalHours < 24 ? $"{(int)age.TotalHours} h ago" : time.ToLocalTime().ToString("MMM d, h:mm tt");
    }



}
