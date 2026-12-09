using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AgentDeck;

// The menu bar and the right-hand workspace tools: Activity, Files, Changes, Browser, Terminal.
public partial class MainWindow
{
    private static readonly HashSet<string> SkipFolders = new(StringComparer.OrdinalIgnoreCase) { ".git", "node_modules", "bin", "obj", ".vs", ".next", "dist" };
    private readonly Dictionary<string, FrameworkElement> tools = [];
    private sealed class Reveal { public string Target = ""; public double Shown; public int Drawn = -1; public long Painted; }
    private readonly Dictionary<TextBox, Reveal> typing = [];
    private long lastTick;
    private string tool = "Activity";
    private TextBox? lastText;
    private TreeView? fileTree;
    private TextBox? fileView, changeView;
    private TextBlock? fileTitle, changeTitle;
    private ListBox? changeList;
    private FileSystemWatcher? fileWatch;
    private string? terminalRoot;

    private void InitWorkspace()
    {
        Motion.Install();
        ((FrameworkElement)Content).SizeChanged += (_, e) => FitWorkspace(e.NewSize.Width);
        ConversationScroll.SizeChanged += (_, e) => ResizeChat(e.NewSize.Width);
        PreviewGotKeyboardFocus += (_, e) => { if (e.NewFocus is TextBox box) lastText = box; };
        PreviewKeyDown += WorkspaceKeys;
        var toolsStop = new CancellationTokenSource();
        Closed += (_, _) => toolsStop.Cancel();
        DeckTools.Host((name, args) => Dispatcher.InvokeAsync(() => AgentTool(name, args)).Task.Unwrap(), toolsStop.Token);
        // Projects keep at least ~3 rows; tools, agents and models scroll below them.
        ProjectsPanel.SizeChanged += (_, _) => SidebarBottom.MaxHeight = Math.Max(140, ProjectsPanel.ActualHeight - 330);
        Loaded += (_, _) => Dispatcher.InvokeAsync(() => ShowTool("Activity", false), System.Windows.Threading.DispatcherPriority.Loaded);
        Closed += (_, _) =>
        {
            routineClock.Stop(); syncTimer?.Stop(); teamTimer?.Stop(); thinkingClock?.Stop();
            CompositionTarget.Rendering -= TypeTick;
            typing.Clear(); tickOn = false;
            StopRemote(); StopMic(); StopTerminal(); fileWatch?.Dispose();
        };
        SettingsPanel.IsVisibleChanged += (_, _) => { if (tools.TryGetValue("Browser", out var browser)) browser.Visibility = SettingsPanel.IsVisible ? Visibility.Hidden : tool == "Browser" ? Visibility.Visible : Visibility.Collapsed; };
    }

    private void ResizeChat(double width)
    {
        if (width <= 0) return;
        var scale = Math.Clamp(1 + (width - 700) / 2400, 1, 1.3);
        ChatScale.ScaleX = ChatScale.ScaleY = scale;
        ConversationContent.MaxWidth = Math.Max(80, (width - 28) * 0.94 / scale);
        ComposerPanel.MaxWidth = Math.Max(80, width);
        Prompt.FontSize = ChatSize * scale;
        bubbleMax = Math.Min(1000, Math.Max(80, ConversationContent.MaxWidth * (width < 500 ? 1 : 0.8)));
        foreach (var row in Conversation.Children.OfType<Panel>())
            foreach (var line in row.Children.OfType<Panel>())
                foreach (var bubble in line.Children.OfType<Border>())
                    if (bubble.Tag is TextBox content)
                    {
                        bubble.MaxWidth = bubbleMax;
                        ShowWhenText(content);
                    }
    }

    internal void FitWorkspace(double width)
    {
        if (width <= 0) return; // not measured yet
        var compact = width < 1200;
        MenuHeads.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        CompactMenu.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        UsageButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible; // the composer ring remains available
        var left = ProjectsPanel.Visibility == Visibility.Visible ? ProjectsColumn.Width.Value : 0;
        MonitorColumn.MaxWidth = Math.Max(300, width - left - 340);
        if (MonitorPanel.Visibility == Visibility.Visible && MonitorColumn.Width.Value > MonitorColumn.MaxWidth)
            MonitorColumn.Width = new GridLength(MonitorColumn.MaxWidth);
    }

    private void OpenCompactMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = CompactMenu };
        foreach (var name in new[] { "File", "Edit", "View", "Help" })
        {
            var group = new MenuItem { Header = name };
            foreach (var (header, gesture, action) in MenuItems(name, (IInputElement?)lastText ?? Prompt))
            {
                if (header == "-") { group.Items.Add(new Separator()); continue; }
                var item = new MenuItem { Header = header, InputGestureText = gesture };
                item.Click += (_, _) => action();
                group.Items.Add(item);
            }
            menu.Items.Add(group);
        }
        menu.IsOpen = true;
    }

    private string Root => project?.Root is { } root && Directory.Exists(root) ? root : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Keyboard shortcuts never animate: they run hundreds of times a day.
    private void WorkspaceKeys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.B: ToggleProjects(this, new RoutedEventArgs()); break;
            case Key.Oem3: ShowTool("Terminal", false); terminalWeb?.Focus(); break;
            case Key.OemComma: ShowSettings(this, new RoutedEventArgs()); break;
            default: return;
        }
        e.Handled = true;
    }

    private void OpenMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var target = (IInputElement?)lastText ?? Prompt;
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, VerticalOffset = 4 };
        foreach (var (header, gesture, action) in MenuItems((string)button.Tag, target))
        {
            if (header == "-") { menu.Items.Add(new Separator()); continue; }
            var item = new MenuItem { Header = header, InputGestureText = gesture };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private (string, string, Action)[] MenuItems(string name, IInputElement target)
    {
        var none = new RoutedEventArgs();
        static (string, string, Action) Line() => ("-", "", () => { });
        return name switch
        {
            "File" =>
            [
                ("Add project…", "", () => AddProject(this, none)),
                ("Attach files…", "", () => AddFiles(this, none)),
                ("Paste image", "", () => PasteImage(this, none)),
                Line(),
                ("Open project folder", "", () => Process.Start("explorer.exe", $"\"{Root}\"")),
                ("Open AgentDeck data folder", "", () => Process.Start("explorer.exe", $"\"{data}\"")),
                Line(),
                ("Exit", "Alt+F4", Close),
            ],
            "Edit" =>
            [
                ("Cut", "Ctrl+X", () => ApplicationCommands.Cut.Execute(null, target)),
                ("Copy", "Ctrl+C", () => ApplicationCommands.Copy.Execute(null, target)),
                ("Paste", "Ctrl+V", () => ApplicationCommands.Paste.Execute(null, target)),
                ("Select all", "Ctrl+A", () => ApplicationCommands.SelectAll.Execute(null, target)),
                Line(),
                ("Skills…", "", () => ShowSkills(this, none)),
                ("Settings…", "Ctrl+,", () => ShowSettings(this, none)),
            ],
            "View" =>
            [
                ("Projects panel", "Ctrl+B", () => ToggleProjects(this, none)),
                ("Workspace panel", "", () => ToggleMonitor(this, none)),
                Line(),
                ("Activity", "", () => ShowTool("Activity")),
                ("Files", "", () => ShowTool("Files")),
                ("Changes", "", () => ShowTool("Changes")),
                ("Browser", "", () => ShowTool("Browser")),
                ("Terminal", "Ctrl+`", () => ShowTool("Terminal")),
                Line(),
                ("Usage limits", "", () => ToggleUsage(this, none)),
            ],
            _ =>
            [
                ("Keyboard shortcuts", "", () => MessageBox.Show(this,
                    "Enter  send\nShift+Enter  new line\nCtrl+B  projects panel\nCtrl+`  terminal\nCtrl+,  settings\nEscape  close settings", "AgentDeck shortcuts")),
                ("About AgentDeck", "", () => MessageBox.Show(this,
                    $"AgentDeck {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\nClaude, Codex and local models in one workspace.\n\nData: {data}", "About AgentDeck")),
            ],
        };
    }

    private void ShowTool(object sender, RoutedEventArgs e) => ShowTool((string)((Button)sender).Tag);

    internal void ShowTool(string name, bool animate = true)
    {
        tool = name;
        if (name != "Activity" && !tools.ContainsKey(name))
        {
            var view = name switch { "Files" => FilesView(), "Changes" => ChangesView(), "Browser" => BrowserView(), _ => TerminalView() };
            tools[name] = view;
            ToolHost.Children.Add(view);
        }
        if (MonitorPanel.Visibility != Visibility.Visible)
            ToggleMonitor(this, new RoutedEventArgs());
        if (name != "Activity" && MonitorColumn.Width.Value < 520)
            MonitorColumn.Width = new GridLength(520);
        FitWorkspace(((FrameworkElement)Content).ActualWidth);
        ActivityView.Visibility = name == "Activity" ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (key, view) in tools)
            view.Visibility = key == name ? Visibility.Visible : Visibility.Collapsed;
        if (animate) Motion.Fade(name == "Activity" ? ActivityView : tools[name]);
        UpdateLayout();
        foreach (var tab in ToolTabs.Children.OfType<Button>())
        {
            var selected = (string)tab.Tag == name;
            tab.Foreground = (Brush)FindResource(selected ? "Text" : "Muted");
            if (!selected) continue;
            var x = tab.TranslatePoint(new Point(0, 0), ToolTabs).X;
            Motion.Slide(ToolIndicatorMove, ToolIndicator, x + 10, Math.Max(0, tab.ActualWidth - 20), animate);
        }
        RefreshTool();
    }

    private void RefreshTool()
    {
        if (tool == "Files" && fileTree is not null) LoadTree();
        if (tool == "Changes" && changeList is not null) _ = LoadChanges();
        if (pty is not null && terminalRoot != Root)
        {
            terminalRoot = Root;
            pty.Write($"Set-Location -LiteralPath '{Root.Replace("'", "''")}'\r");
        }
    }

    private TextBox CodeBox() => new()
    {
        IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(12, 10, 12, 10),
        Background = (Brush)FindResource("Canvas"), BorderThickness = new Thickness(0), AcceptsReturn = true,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private TextBlock Caption(string text) => new() { Text = text, Foreground = (Brush)FindResource("Muted"), FontSize = 12, Margin = new Thickness(4, 0, 0, 8), TextTrimming = TextTrimming.CharacterEllipsis };

    private static Grid Split(UIElement top, UIElement bottom)
    {
        var grid = new Grid { RowDefinitions = { new() { Height = new GridLength(2, GridUnitType.Star) }, new() { Height = new GridLength(6) }, new() { Height = new GridLength(3, GridUnitType.Star) } } };
        Grid.SetRow(bottom, 2);
        var splitter = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent };
        Grid.SetRow(splitter, 1);
        grid.Children.Add(top);
        grid.Children.Add(splitter);
        grid.Children.Add(bottom);
        return grid;
    }

    private static StackPanel Glyph(string glyph, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Children =
        {
            new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0, 2, 8, 0), Opacity = 0.75 },
            new TextBlock { Text = text },
        },
    };

    private FrameworkElement FilesView()
    {
        fileTree = new TreeView { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("Text") };
        ScrollViewer.SetHorizontalScrollBarVisibility(fileTree, ScrollBarVisibility.Disabled);
        fileTree.Resources[SystemColors.HighlightBrushKey] = FindResource("Control");
        fileTree.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = FindResource("Control");
        fileTree.Resources[SystemColors.HighlightTextBrushKey] = FindResource("Text");
        fileTree.SelectedItemChanged += (_, e) => { if (e.NewValue is TreeViewItem { Tag: string path } && File.Exists(path)) OpenFile(path); };
        fileTitle = Caption("Pick a file to view it. It updates live as agents edit it.");
        fileView = CodeBox();
        var bottom = new DockPanel();
        DockPanel.SetDock(fileTitle, Dock.Top);
        bottom.Children.Add(fileTitle);
        bottom.Children.Add(fileView);
        LoadTree();
        return Split(fileTree, bottom);
    }

    private string? treeRoot;

    private void LoadTree()
    {
        if (fileTree is null || treeRoot == Root) return;
        treeRoot = Root;
        fileTree.Items.Clear();
        foreach (var item in Children(Root)) fileTree.Items.Add(item);
    }

    private IEnumerable<TreeViewItem> Children(string folder)
    {
        string[] dirs, files;
        try
        {
            dirs = Directory.GetDirectories(folder).Where(d => !SkipFolders.Contains(Path.GetFileName(d))).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            files = Directory.GetFiles(folder).Order(StringComparer.OrdinalIgnoreCase).Take(500).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
        foreach (var dir in dirs)
        {
            var item = new TreeViewItem { Header = Glyph("", Path.GetFileName(dir)), Tag = dir, Foreground = (Brush)FindResource("Text") };
            item.Items.Add("…");
            item.Expanded += (_, e) =>
            {
                if (e.OriginalSource != item || item.Items.Count != 1 || item.Items[0] is not string) return;
                item.Items.Clear();
                foreach (var child in Children(dir)) item.Items.Add(child);
            };
            yield return item;
        }
        foreach (var file in files)
            yield return new TreeViewItem { Header = Glyph("", Path.GetFileName(file)), Tag = file, Foreground = (Brush)FindResource("Text") };
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Preview(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 1_000_000) return $"(file is {info.Length / 1024:N0} KB; too large to preview)";
        var text = ReadShared(path);
        return text.AsSpan(0, Math.Min(text.Length, 8000)).Contains('\0') ? "(binary file)" : text;
    }

    private void OpenFile(string path)
    {
        if (fileView is null || fileTitle is null) return;
        try { fileView.Text = Preview(path); } catch (IOException ex) { fileView.Text = ex.Message; }
        fileTitle.Text = Path.GetRelativePath(Root, path) + "  ·  live";
        fileWatch?.Dispose();
        fileWatch = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size, EnableRaisingEvents = true };
        fileWatch.Changed += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            try
            {
                var offset = fileView.VerticalOffset;
                fileView.Text = Preview(path);
                fileView.ScrollToVerticalOffset(offset);
            }
            catch (IOException) { } // mid-write; the next change event reloads it
        });
    }

    private FrameworkElement ChangesView()
    {
        if (project?.Root is null)
        {
            var choose = new Button { Content = "Choose a folder", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
            choose.Click += (_, _) => { if (ChooseFolder()) ShowTool("Changes"); };
            return new StackPanel { Margin = new Thickness(16), Children = { new TextBlock { Text = "No folder yet", FontWeight = FontWeights.SemiBold, FontSize = 15 },
                new TextBlock { Text = "Choose the folder this chat works in to see what the agent changed.", Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }, choose } };
        }
        changeList = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12 };
        changeList.SelectionChanged += async (_, _) =>
        {
            if (changeList.SelectedItem is not string line || changeView is null || changeTitle is null) return;
            var path = line[3..].Split(" -> ")[^1].Trim('"');
            changeTitle.Text = path;
            changeView.Text = line.StartsWith("??") ? Preview(Path.Combine(Root, path)) : await Git(Root, "diff", "HEAD", "--", path);
        };
        var refresh = new Button { Content = "Refresh", Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Right };
        refresh.Click += async (_, _) => await LoadChanges();
        changeTitle = Caption("Select a change to see its diff.");
        changeView = CodeBox();
        var top = new DockPanel();
        DockPanel.SetDock(refresh, Dock.Top);
        top.Children.Add(refresh);
        top.Children.Add(changeList);
        var bottom = new DockPanel();
        DockPanel.SetDock(changeTitle, Dock.Top);
        bottom.Children.Add(changeTitle);
        bottom.Children.Add(changeView);
        _ = LoadChanges();
        return Split(top, bottom);
    }

    private async Task LoadChanges()
    {
        if (changeList is null) return;
        var status = await Git(Root, "status", "--porcelain=v1", "-uall");
        changeList.ItemsSource = status.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(x => x.Length > 3).ToArray();
        if (changeTitle is not null && changeList.Items.Count == 0)
            changeTitle.Text = status.Contains("not a git repository") ? "This project is not a git repository." : "No changes.";
    }

    private static async Task<string> Git(string root, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        try
        {
            using var git = Process.Start(start)!;
            var output = git.StandardOutput.ReadToEndAsync();
            var error = await git.StandardError.ReadToEndAsync();
            await git.WaitForExitAsync();
            return git.ExitCode == 0 ? await output : error;
        }
        catch (System.ComponentModel.Win32Exception) { return "git is not installed or not on PATH."; }
    }

    internal WebView2? BrowserWeb { get; private set; }

    // One environment for every WebView2 in the app (they must agree on options). With agent control on it opens the local debugging port
    // that Codex and Claude Code reach through chrome-devtools-mcp.
    private Task<CoreWebView2Environment>? webEnvironment;
    private Task<CoreWebView2Environment> WebEnvironment() => webEnvironment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(data, "webview"),
        new CoreWebView2EnvironmentOptions(BrowserDriver.Control ? $"--remote-debugging-port={BrowserDriver.Port}" : ""));

    // For agents: open the Browser tab if needed and wait for the page engine to start.
    private async Task<WebView2> OpenBrowserForAgentAsync()
    {
        ShowTool("Browser", false);
        for (var i = 0; i < 100 && BrowserWeb?.CoreWebView2 is null; i++) await Task.Delay(150);
        return BrowserWeb is { CoreWebView2: not null } web ? web : throw new InvalidOperationException("The in-app browser did not start.");
    }

    private FrameworkElement BrowserView()
    {
        var address = new TextBox { Text = "https://www.google.com", VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 32 };
        var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(20, 23, 25) };
        BrowserWeb = web;
        Button Nav(string glyph, string name, Action act)
        {
            var b = new Button { Style = (Style)FindResource("RoundIcon"), Width = 30, Height = 30, ToolTip = name, Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12 } };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { if (web.CoreWebView2 is not null) act(); };
            return b;
        }
        void Go()
        {
            var text = address.Text.Trim();
            var url = Uri.TryCreate(text, UriKind.Absolute, out var full) && full.Scheme is "http" or "https" ? full
                : !text.Contains(' ') && text.Contains('.') ? new Uri("https://" + text)
                : new Uri("https://www.google.com/search?q=" + Uri.EscapeDataString(text));
            if (web.CoreWebView2 is not null) web.CoreWebView2.Navigate(url.AbsoluteUri);
        }
        address.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } };
        address.GotKeyboardFocus += (_, _) => address.SelectAll();
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var b in new[] { Nav("", "Back", () => web.GoBack()), Nav("", "Forward", () => web.GoForward()), Nav("", "Reload", () => web.Reload()) })
        {
            DockPanel.SetDock(b, Dock.Left);
            bar.Children.Add(b);
        }
        var outside = Nav("", "Open in your browser", () => Process.Start(new ProcessStartInfo(web.Source.AbsoluteUri) { UseShellExecute = true }));
        DockPanel.SetDock(outside, Dock.Right);
        bar.Children.Add(outside);
        address.Margin = new Thickness(6, 0, 6, 0);
        bar.Children.Add(address);
        var view = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        view.Children.Add(bar);
        view.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = web });
        view.Loaded += async (_, _) =>
        {
            if (web.CoreWebView2 is not null) return;
            try
            {
                await web.EnsureCoreWebView2Async(await WebEnvironment());
                web.CoreWebView2!.SourceChanged += (_, _) => { if (!address.IsKeyboardFocused) address.Text = web.Source.AbsoluteUri; };
                if (!browserReady.Task.IsCompleted) Go(); // an agent's first browser_open navigates instead
                browserReady.TrySetResult();
            }
            catch (Exception ex)
            {
                view.Children.Add(Caption("The browser needs the Microsoft WebView2 runtime: " + ex.Message));
                browserReady.TrySetException(ex);
            }
        };
        return view;
    }

    private readonly TaskCompletionSource browserReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Tool calls from agents (DeckTools): they run in the visible Terminal and Browser tabs.
    private async Task<string> AgentTool(string name, System.Text.Json.Nodes.JsonObject args)
    {
        string Arg(string key) => args[key]?.GetValue<string>() ?? throw new InvalidOperationException($"{key} is required.");
        int Num(string key, int fallback, int max) => Math.Clamp(args[key]?.GetValue<int>() ?? fallback, 1, max);
        AgentActivity.Report(name.StartsWith("browser") ? ActivityKind.Browser : ActivityKind.Command,
            args["command"]?.ToString() ?? args["url"]?.ToString() ?? name);
        switch (name)
        {
            case "terminal_run":
            {
                var command = Arg("command");
                if ((RunMode.SelectedItem as string ?? "Ask") is "Ask" or "Plan")
                    Notify(NotifyEvent.Calling, "An agent wants to run a command");
                if ((RunMode.SelectedItem as string ?? "Ask") is "Ask" or "Plan" &&
                    MessageBox.Show(this, $"An agent wants to run this in the Terminal:\n\n{command}\n\nRun it?", "Agent terminal command",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return "The user declined to run that command.";
                ShowTool("Terminal");
                Log("Agent ran in Terminal: " + command);
                return await RunTerminalForAgent(command, TimeSpan.FromSeconds(Num("timeout_seconds", 120, 600)));
            }
            case "terminal_read":
                var all = TerminalText;
                return all[Math.Max(0, all.Length - Num("chars", 4000, 50_000))..];
            case "browser_open":
            {
                var text = Arg("url").Trim();
                var url = Uri.TryCreate(text, UriKind.Absolute, out var full) && full.Scheme is "http" or "https" ? full
                    : !text.Contains(' ') && text.Contains('.') ? new Uri("https://" + text)
                    : new Uri("https://www.google.com/search?q=" + Uri.EscapeDataString(text));
                var web = await AgentBrowser();
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                void Loaded(object? s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult(e.IsSuccess);
                web.CoreWebView2.NavigationCompleted += Loaded;
                Log("Agent opened " + url.AbsoluteUri);
                web.CoreWebView2.Navigate(url.AbsoluteUri);
                var ok = await Task.WhenAny(done.Task, Task.Delay(30_000)) == done.Task && done.Task.Result;
                web.CoreWebView2.NavigationCompleted -= Loaded;
                return $"{(ok ? "Loaded" : "Still loading or failed")}: {web.CoreWebView2.DocumentTitle}\n{web.Source}";
            }
            case "browser_read":
            {
                var web = await AgentBrowser();
                var json = await web.CoreWebView2.ExecuteScriptAsync("document.title + '\\n' + location.href + '\\n\\n' + (document.body ? document.body.innerText : '')");
                var page = System.Text.Json.JsonSerializer.Deserialize<string>(json) ?? "";
                var max = Num("max_chars", 20_000, 100_000);
                return page.Length > max ? page[..max] + "\n[truncated]" : page;
            }
            case "browser_run_js":
            {
                var web = await AgentBrowser();
                Log("Agent ran a script in the Browser");
                return await web.CoreWebView2.ExecuteScriptAsync(Arg("script"));
            }
            default: return $"Error: unknown tool {name}.";
        }
    }

    private async Task<WebView2> AgentBrowser()
    {
        ShowTool("Browser");
        await browserReady.Task;
        return BrowserWeb!;
    }

    // Runs in the visible terminal; output is teed to a temp file so the agent gets exactly that command's output.
    internal async Task<string> RunTerminalForAgent(string command, TimeSpan timeout)
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var file = Path.Combine(Path.GetTempPath(), $"agentdeck-{id}.txt");
        RunTerminal($"& {{ {command} }} *>&1 | Tee-Object -FilePath '{file}'; 'AGENTDECK-DONE-' + '{id}'");
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (TerminalText.Contains("AGENTDECK-DONE-" + id))
            {
                var output = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
                try { File.Delete(file); } catch (IOException) { }
                return output.Length == 0 ? "(no output)" : output.Length > 30_000 ? output[^30_000..] : output;
            }
            await Task.Delay(150).ConfigureAwait(false); // polls a thread-safe log, so it never needs the UI thread
        }
        return $"Error: the command was still running after {timeout.TotalSeconds:0}s. Call terminal_read later for its output.";
    }
    private Microsoft.Web.WebView2.Wpf.WebView2? terminalWeb;
    private Pty? pty;
    private bool terminalReady;
    private readonly List<byte[]> terminalPending = [];
    private short termCols = 100, termRows = 28;
    private readonly System.Text.Decoder terminalDecoder = new UTF8Encoding(false).GetDecoder();

    // A real terminal: xterm.js in WebView2 drawing a Windows pseudo console. Click in and type; colors, history, Tab completion and full-screen programs work.
    private FrameworkElement TerminalView()
    {
        terminalWeb = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(20, 23, 25) };
        var admin = new Button { Content = Glyph("", "Admin terminal"), Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4), ToolTip = "Open an elevated PowerShell in this project (Windows asks first)" };
        admin.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("powershell.exe", $"-NoExit -Command Set-Location -LiteralPath '{Root.Replace("'", "''")}'") { UseShellExecute = true, Verb = "runas" });
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { TerminalWrite("Admin terminal cancelled at the Windows prompt."); }
        };
        var restart = new Button { Content = "Restart", Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4) };
        restart.Click += (_, _) => { StartTerminal(); terminalWeb?.Focus(); };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(restart);
        bar.Children.Add(admin);
        var view = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        view.Children.Add(bar);
        view.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = terminalWeb });
        view.Loaded += async (_, _) => await InitTerminalPageAsync(view);
        StartTerminal();
        return view;
    }

    private async Task InitTerminalPageAsync(DockPanel view)
    {
        if (terminalWeb is null || terminalWeb.CoreWebView2 is not null) return;
        try
        {
            await terminalWeb.EnsureCoreWebView2Async(await WebEnvironment());
            var core = terminalWeb.CoreWebView2!;
            core.SetVirtualHostNameToFolderMapping("agentdeck.terminal", Path.Combine(AppContext.BaseDirectory, "Terminal"), CoreWebView2HostResourceAccessKind.Allow);
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.WebMessageReceived += (_, e) =>
            {
                using var message = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson);
                var root = message.RootElement;
                switch (root.Str("t"))
                {
                    case "data": if (root.Str("d") is string typed) pty?.Write(typed); break;
                    case "resize":
                        termCols = (short)Math.Clamp(root.Int("c") ?? 100, 2, 500);
                        termRows = (short)Math.Clamp(root.Int("r") ?? 28, 2, 200);
                        pty?.Resize(termCols, termRows);
                        break;
                    case "ready":
                        terminalReady = true;
                        foreach (var chunk in terminalPending) PostToTerminal(chunk);
                        terminalPending.Clear();
                        break;
                }
            };
            core.Navigate("https://agentdeck.terminal/index.html");
        }
        catch (Exception ex) { view.Children.Add(Caption("The terminal needs the Microsoft WebView2 runtime: " + ex.Message)); }
    }

    private void PostToTerminal(byte[] bytes)
    {
        if (terminalWeb?.CoreWebView2 is { } core) core.PostWebMessageAsJson("\"" + Convert.ToBase64String(bytes) + "\"");
    }

    /// <summary>Types a command into the terminal and presses Enter.</summary>
    internal void RunTerminal(string command)
    {
        if (pty is null) StartTerminal();
        pty!.Write(command + "\r");
    }

    private readonly StringBuilder terminalLog = new();
    internal string TerminalText { get { lock (terminalLog) return terminalLog.ToString(); } }

    [System.Text.RegularExpressions.GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[()][0-9A-B]|[=>])")]
    private static partial System.Text.RegularExpressions.Regex Escapes();

    private void StartTerminal()
    {
        StopTerminal();
        terminalRoot = Root;
        Directory.CreateDirectory(terminalRoot);
        var started = Pty.Start("powershell.exe -NoLogo", terminalRoot, termCols, termRows);
        started.Output += bytes =>
        {
            var chars = new char[terminalDecoder.GetCharCount(bytes, 0, bytes.Length)];
            terminalDecoder.GetChars(bytes, 0, bytes.Length, chars, 0);
            var text = new string(chars);
            // Windows asks the terminal where the cursor is before it shows anything. With no screen attached yet (or in tests) nobody would answer, so answer for it.
            if (!terminalReady && text.Contains("[6n")) started.Write("[1;1R");
            lock (terminalLog)
            {
                terminalLog.Append(Escapes().Replace(text, ""));
                if (terminalLog.Length > 200_000) terminalLog.Remove(0, 50_000);
            }
            Dispatcher.InvokeAsync(() => { if (terminalReady) PostToTerminal(bytes); else terminalPending.Add(bytes); });
        };
        started.Exited += () => { if (ReferenceEquals(pty, started)) TerminalWrite("[shell exited. Click Restart to open a new one.]"); };
        pty = started;
        TerminalWrite($"PowerShell in {terminalRoot}");
    }

    private void StopTerminal()
    {
        var old = pty;
        pty = null;
        old?.Dispose();
    }

    // Host notes drawn in the terminal and kept in the log.
    private void TerminalWrite(string line)
    {
        lock (terminalLog) terminalLog.AppendLine(line);
        var bytes = Encoding.UTF8.GetBytes("\r\n\u001b[2m" + line + "\u001b[0m\r\n");
        Dispatcher.InvokeAsync(() => { if (terminalReady) PostToTerminal(bytes); else terminalPending.Add(bytes); });
    }

    // Agent replies arrive in bursts. They are revealed at a steady pace that eases toward the newest text (never in jumps), snaps to word ends,
    // and repaints at most about 30 times a second so long answers stay smooth.
    private void Type(TextBox box, string text)
    {
        if (!Motion.On)
        {
            ShowAnswer(box, text);
            ShowWhenText(box);
            FollowEnd();
            return;
        }
        if (!typing.TryGetValue(box, out var reveal)) typing[box] = reveal = new Reveal();
        reveal.Target = text;
        reveal.Shown = Math.Min(reveal.Shown, text.Length);
        if (typing.Count == 1 && !tickOn) { tickOn = true; lastTick = System.Diagnostics.Stopwatch.GetTimestamp(); CompositionTarget.Rendering += TypeTick; }
    }

    private bool tickOn;

    private void TypeTick(object? sender, EventArgs e)
    {
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var dt = Math.Clamp((now - lastTick) / (double)System.Diagnostics.Stopwatch.Frequency, 0, 0.1);
        lastTick = now;
        var painted = false;
        foreach (var (box, reveal) in typing.ToArray())
        {
            var gap = reveal.Target.Length - reveal.Shown;
            reveal.Shown = Math.Min(reveal.Target.Length, reveal.Shown + Math.Max(70, gap * 5) * dt);
            var whole = (int)reveal.Shown;
            var finished = whole >= reveal.Target.Length;
            if (!finished)
                while (whole > 0 && whole < reveal.Target.Length && whole - (int)reveal.Shown < 8 && !char.IsWhiteSpace(reveal.Target[whole - 1])) whole++;
            var due = (now - reveal.Painted) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= 33;
            if (whole != reveal.Drawn && (due || finished))
            {
                ShowAnswer(box, reveal.Target[..Math.Min(whole, reveal.Target.Length)]);
                ShowWhenText(box);
                reveal.Drawn = whole;
                reveal.Painted = now;
                painted = true;
            }
            if (finished) typing.Remove(box);
        }
        if (painted) FollowEnd();
        if (typing.Count == 0) { CompositionTarget.Rendering -= TypeTick; tickOn = false; }
    }

    // Keep following new output only while the reader is already at the bottom.
    private void FollowEnd()
    {
        if (ConversationScroll.ScrollableHeight - ConversationScroll.VerticalOffset < 160)
            ConversationScroll.ScrollToEnd();
    }
}
