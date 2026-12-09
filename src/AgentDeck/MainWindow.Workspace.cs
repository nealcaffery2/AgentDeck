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
    private readonly Dictionary<TextBox, (string Target, int Shown)> typing = [];
    private string tool = "Activity";
    private TextBox? lastText;
    private TreeView? fileTree;
    private TextBox? fileView, changeView, terminalOut;
    private TextBlock? fileTitle, changeTitle;
    private ListBox? changeList;
    private FileSystemWatcher? fileWatch;
    private Process? terminal;
    private string? terminalRoot;

    private void InitWorkspace()
    {
        Motion.Install();
        PreviewGotKeyboardFocus += (_, e) => { if (e.NewFocus is TextBox box) lastText = box; };
        PreviewKeyDown += WorkspaceKeys;
        var toolsStop = new CancellationTokenSource();
        Closed += (_, _) => toolsStop.Cancel();
        DeckTools.Host((name, args) => Dispatcher.InvokeAsync(() => AgentTool(name, args)).Task.Unwrap(), toolsStop.Token);
        // Projects keep at least ~3 rows; tools, agents and models scroll below them.
        ProjectsPanel.SizeChanged += (_, _) => SidebarBottom.MaxHeight = Math.Max(140, ProjectsPanel.ActualHeight - 330);
        Loaded += (_, _) => Dispatcher.InvokeAsync(() => ShowTool("Activity", false), System.Windows.Threading.DispatcherPriority.Loaded);
        Closed += (_, _) => { StopTerminal(); fileWatch?.Dispose(); };
        SettingsPanel.IsVisibleChanged += (_, _) => { if (tools.TryGetValue("Browser", out var browser)) browser.Visibility = SettingsPanel.IsVisible ? Visibility.Hidden : tool == "Browser" ? Visibility.Visible : Visibility.Collapsed; };
    }

    private string Root => project?.Root is { } root && Directory.Exists(root) ? root : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Keyboard shortcuts never animate: they run hundreds of times a day.
    private void WorkspaceKeys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.B: ToggleProjects(this, new RoutedEventArgs()); break;
            case Key.Oem3: ShowTool("Terminal", false); terminalInput?.Focus(); break;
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
        if (terminal is { HasExited: false } && terminalRoot != Root)
        {
            terminalRoot = Root;
            terminal.StandardInput.WriteLine($"Set-Location -LiteralPath '{Root.Replace("'", "''")}'");
            terminal.StandardInput.WriteLine();
            TerminalWrite($"\n— now in {Root}");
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

    private FrameworkElement BrowserView()
    {
        var address = new TextBox { Text = "https://www.google.com", VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 32 };
        var web = deckWeb = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(20, 23, 25) };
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
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(data, "webview"));
                await web.EnsureCoreWebView2Async(environment);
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

    private TextBox? terminalInput;
    private WebView2? deckWeb;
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
        return deckWeb!;
    }

    internal async Task<string> RunTerminalForAgent(string command, TimeSpan timeout)
    {
        var marker = "AGENTDECK-DONE-" + Guid.NewGuid().ToString("N")[..8];
        var start = TerminalText.Length;
        RunTerminal(command);
        terminal!.StandardInput.WriteLine($"'{marker}'");
        terminal.StandardInput.WriteLine();
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            var text = TerminalText;
            var end = text.IndexOf(marker, Math.Min(start, text.Length), StringComparison.Ordinal);
            if (end >= 0)
            {
                var output = text[Math.Min(start, end)..end].Replace("PS> " + command, "").Trim();
                return output.Length == 0 ? "(no output)" : output.Length > 30_000 ? output[^30_000..] : output;
            }
            await Task.Delay(150).ConfigureAwait(false); // polls a thread-safe log, so it never needs the UI thread
        }
        return $"Error: the command was still running after {timeout.TotalSeconds:0}s. Call terminal_read later for its output.";
    }

    private FrameworkElement TerminalView()
    {
        terminalOut = CodeBox();
        terminalOut.TextWrapping = TextWrapping.Wrap;
        terminalInput = new TextBox { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        var history = new List<string>();
        var back = 0;
        terminalInput.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                var command = terminalInput.Text;
                terminalInput.Clear();
                if (command.Trim().Length > 0) history.Add(command);
                back = 0;
                RunTerminal(command);
                e.Handled = true;
            }
            else if (e.Key is Key.Up or Key.Down && history.Count > 0)
            {
                back = Math.Clamp(back + (e.Key == Key.Up ? 1 : -1), 0, history.Count);
                terminalInput.Text = back == 0 ? "" : history[^back];
                terminalInput.CaretIndex = terminalInput.Text.Length;
                e.Handled = true;
            }
        };
        var admin = new Button { Content = Glyph("", "Admin terminal"), Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4), ToolTip = "Open an elevated PowerShell in this project (Windows asks first)" };
        admin.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("powershell.exe", $"-NoExit -Command Set-Location -LiteralPath '{Root.Replace("'", "''")}'") { UseShellExecute = true, Verb = "runas" });
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { TerminalWrite("Admin terminal cancelled at the Windows prompt."); }
        };
        var restart = new Button { Content = "Restart", Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4) };
        restart.Click += (_, _) => StartTerminal();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(restart);
        bar.Children.Add(admin);
        var view = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(terminalInput, Dock.Bottom);
        view.Children.Add(bar);
        view.Children.Add(terminalInput);
        view.Children.Add(terminalOut);
        StartTerminal();
        return view;
    }

    internal void RunTerminal(string command)
    {
        if (terminal is not { HasExited: false }) StartTerminal();
        TerminalWrite($"PS> {command}");
        // Hosted PowerShell reads stdin in blocks: a blank line runs what came before it.
        terminal!.StandardInput.WriteLine(command);
        terminal.StandardInput.WriteLine();
    }

    private readonly StringBuilder terminalLog = new();
    internal string TerminalText { get { lock (terminalLog) return terminalLog.ToString(); } }

    private void StartTerminal()
    {
        StopTerminal();
        terminalRoot = Root;
        var start = new ProcessStartInfo("powershell.exe")
        {
            WorkingDirectory = terminalRoot, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { "-NoLogo", "-NoProfile", "-Command", "-" },
        };
        terminal = Process.Start(start)!;
        terminal.OutputDataReceived += (_, e) => { if (e.Data is not null) TerminalWrite(e.Data); };
        terminal.ErrorDataReceived += (_, e) => { if (e.Data is not null) TerminalWrite(e.Data); };
        terminal.BeginOutputReadLine();
        terminal.BeginErrorReadLine();
        terminal.StandardInput.WriteLine(); // absorbs a byte-order mark on the first line
        terminal.StandardInput.WriteLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8");
        terminal.StandardInput.WriteLine();
        TerminalWrite($"PowerShell in {terminalRoot}");
    }

    private void StopTerminal()

    {
        try { if (terminal is { HasExited: false }) terminal.Kill(true); } catch (InvalidOperationException) { }
        terminal?.Dispose();
        terminal = null;
    }

    private void TerminalWrite(string line)
    {
        lock (terminalLog)
        {
            terminalLog.AppendLine(line);
            if (terminalLog.Length > 200_000) terminalLog.Remove(0, 50_000);
        }
        Dispatcher.InvokeAsync(() => ShowTerminalLine(line));
    }

    private void ShowTerminalLine(string line)
    {
        if (terminalOut is null) return;
        terminalOut.AppendText(line + "\n");
        if (terminalOut.Text.Length > 200_000) terminalOut.Text = terminalOut.Text[^150_000..];
        terminalOut.ScrollToEnd();
    }

    // Agent replies arrive in bursts; reveal them at an even pace that speeds up when far behind.
    private void Type(TextBox box, string text)
    {
        if (!Motion.On)
        {
            ShowAnswer(box, text);
            ShowWhenText(box);
            FollowEnd();
            return;
        }
        var shown = typing.TryGetValue(box, out var current) ? Math.Min(current.Shown, text.Length) : 0;
        if (typing.Count == 0) CompositionTarget.Rendering += TypeTick;
        typing[box] = (text, shown);
    }

    private void TypeTick(object? sender, EventArgs e)
    {
        foreach (var (box, (target, shown)) in typing.ToArray())
        {
            var next = Math.Min(target.Length, shown + Math.Max(3, (target.Length - shown) / 12));
            ShowAnswer(box, target[..next]);
            ShowWhenText(box);
            if (next >= target.Length) typing.Remove(box); else typing[box] = (target, next);
        }
        FollowEnd();
        if (typing.Count == 0) CompositionTarget.Rendering -= TypeTick;
    }

    // Keep following new output only while the reader is already at the bottom.
    private void FollowEnd()
    {
        if (ConversationScroll.ScrollableHeight - ConversationScroll.VerticalOffset < 160)
            ConversationScroll.ScrollToEnd();
    }
}
