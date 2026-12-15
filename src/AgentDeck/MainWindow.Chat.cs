using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentDeck;

// Chat extras: the "Used X, ran N commands" line, copy and reply on every message, and cards for files agents hand back.
public partial class MainWindow
{
    private readonly List<AgentUse> runActivity = [];
    internal readonly List<AgentUse> sessionActivity = [];
    private TextBlock? activityLine;

    private void InitChat()
    {
        void Used(AgentUse item) => Dispatcher.InvokeAsync(() => OnActivity(item));
        AgentActivity.Used += Used;
        Closed += (_, _) => AgentActivity.Used -= Used;
    }

    internal void OnActivity(AgentUse item)
    {
        runActivity.Add(item);
        sessionActivity.Add(item);
        if (activityLine is null)
        {
            activityLine = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 13, Margin = new Thickness(14, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };
            Conversation.Children.Add(activityLine);
        }
        activityLine.Text = "⚡  " + AgentActivity.Summary(runActivity);
        activityLine.ToolTip = string.Join("\n", runActivity.Select(a => $"{a.Kind}: {a.Detail}"));
        RefreshOverview();
    }

    private void StartActivity()
    {
        runActivity.Clear();
        activityLine = null;
    }

    // One look for every action under a message: same stroke icon, size, spacing and theme color.
    internal Button ActionButton(string path, string tip, Action act, bool active = false)
    {
        var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Width = 14, Height = 14, Stretch = Stretch.Uniform, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Stroke = (Brush)FindResource(active ? "Mint" : "Text"), Opacity = active ? 1 : 0.7 };
        var button = new Button { Content = icon, Style = (Style)FindResource("QuietButton"), ToolTip = tip, Padding = new Thickness(0), Width = 28, Height = 28, MinWidth = 28, MinHeight = 28,
            Margin = new Thickness(0, 0, 2, 0), HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => act();
        return button;
    }

    // The real clipboard retries without freezing the window; a swapped seam (tests) runs as is, so no path touches the shared clipboard.
    private static Task<bool> CopyTextAsync(string text) => CopyText == (Func<string, bool>)TryCopy ? TryCopyAsync(text) : Task.FromResult(CopyText(text));

    // Double-click copies the whole thing (a message, an author or agent name) instead of one word, and selects it where text can be selected.
    // Dragging still selects part of a message.
    internal static Func<string, bool> CopyText = TryCopy; // tests swap this so they never touch the shared clipboard
    internal T CopyOnDoubleClick<T>(T element, Func<T, string> text) where T : UIElement
    {
        element.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2 || text(element).Trim() is not { Length: > 0 } value) return;
            (element as System.Windows.Controls.Primitives.TextBoxBase)?.SelectAll();
            ComposerStatus.Text = CopyText(value) ? "Copied." : "Copy failed. Try again.";
            e.Handled = true;
        };
        return element;
    }

    private const string CopyIcon = "M9,9 H20 V20 H9 Z M5,15 V4 H15", CheckIcon = "M4,12 L9,17 L20,6";

    // Copy and reply under each message; faint until the pointer is over the message.
    private FrameworkElement MessageActions(Entry entry)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        Button? copy = null;
        copy = ActionButton(CopyIcon, "Copy", async () =>
        {
            if (await CopyTextAsync(TextSafety.Answer(entry.Text))) Copied(copy!);
            else ComposerStatus.Text = "Copy failed. Try again.";
        });
        bar.Children.Add(copy);
        bar.Children.Add(ActionButton("M9,14 L4,9 L9,4 M4,9 H14 A6,6 0 0 1 14,21 H11", "Reply", () => ReplyTo(entry)));
        return bar;
    }

    // "Copied." in the status line was far from the click; the icon itself turns into a check for 1.2 s instead.
    private void Copied(Button button)
    {
        if (button.Content is not System.Windows.Shapes.Path icon) return;
        void Swap(string path, bool done)
        {
            icon.Data = Geometry.Parse(path);
            icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, done ? "Mint" : "Text");
            icon.Opacity = done ? 1 : 0.7;
            button.ToolTip = done ? "Copied" : "Copy";
            System.Windows.Automation.AutomationProperties.SetName(button, done ? "Copied" : "Copy");
            Motion.Fade(icon, 140);
        }
        Swap(CheckIcon, true);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        timer.Tick += (_, _) => { timer.Stop(); Swap(CopyIcon, false); };
        timer.Start();
    }

    // Quotes the message into the composer so the agent knows exactly what you mean.
    internal void ReplyTo(Entry entry)
    {
        var text = TextSafety.Answer(entry.Text).Trim();
        var quote = string.Join("\n", Cap(text, 400).Split('\n').Take(6).Select(l => "> " + l));
        Prompt.Text = $"> {entry.Author}:\n{quote}\n\n" + Prompt.Text;
        Prompt.CaretIndex = Prompt.Text.Length;
        Prompt.Focus();
    }

    [GeneratedRegex(@"(?<![\w/])[A-Za-z]:[\\/][^\s""'<>|*?\r\n`]+\.[A-Za-z0-9]{1,8}\b")]
    private static partial Regex FilePaths();

    // Paths with spaces: inside quotes or backticks, as a markdown link target, or alone on a line (a list bullet allowed).
    [GeneratedRegex(@"[""'`]([A-Za-z]:[\\/][^""'`\r\n<>|*?]+?\.[A-Za-z0-9]{1,8})[""'`]|\]\(<?([A-Za-z]:[\\/][^)\r\n<>|*?]+?\.[A-Za-z0-9]{1,8})>?\)|^[ \t]*(?:[-*•][ \t]+)?([A-Za-z]:[\\/][^\r\n""<>|*?]+\.[A-Za-z0-9]{1,8})[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex SpacedPaths();

    [GeneratedRegex(@"file:///([A-Za-z]:/[^\s""'<>)\]`]+)", RegexOptions.IgnoreCase)]
    private static partial Regex FileLinks();

    /// <summary>Every local file path a reply names, in order, without checking the disk.</summary>
    internal static IEnumerable<string> NamedPaths(string text) =>
        SpacedPaths().Matches(text).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value)
            .Concat(FileLinks().Matches(text).Select(m => Uri.UnescapeDataString(m.Groups[1].Value).Replace('/', '\\')))
            .Concat(FilePaths().Matches(text).Select(m => m.Value))
            .Select(p => p.Trim().TrimEnd('.', ',', ')', ';'))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    internal static string[] HandedFiles(string text) => NamedPaths(text).Where(File.Exists).Take(8).ToArray();

    private static readonly HashSet<string> RunnableTypes = new(StringComparer.OrdinalIgnoreCase) {
        ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".msi", ".scr", ".lnk", ".com", ".vbe", ".jse", ".wsf", ".hta", ".psm1",
        // Also run, install or change settings when opened through the shell.
        ".jar", ".pif", ".cpl", ".reg", ".application", ".appref-ms", ".msix", ".msixbundle", ".appx", ".appxbundle", ".msp", ".wsh",
        ".ps1xml", ".gadget", ".inf", ".scf", ".url", ".library-ms", ".settingcontent-ms", ".diagcab", ".xll",
    };

    /// <summary>File types that run code when opened: an agent's file card asks before opening one.</summary>
    internal static bool Runnable(string path) => RunnableTypes.Contains(Path.GetExtension(path));

    private void AddFileCards(Panel card, string raw)
    {
        var files = HandedFiles(raw);
        var old = card.Children.OfType<FrameworkElement>().FirstOrDefault(x => x.Tag as string == "files");
        if (old?.ToolTip as string == string.Join("|", files)) return;
        if (old is not null) card.Children.Remove(old);
        if (files.Length == 0) return;
        var panel = new WrapPanel { Tag = "files", ToolTip = string.Join("|", files) };
        ToolTipService.SetIsEnabled(panel, false);
        foreach (var file in files) panel.Children.Add(FileCard(file));
        card.Children.Add(panel);
    }

    // A file an agent made: open it, show it in its folder, or save a copy somewhere else.
    internal FrameworkElement FileCard(string path)
    {
        var info = new FileInfo(path);
        var grid = new DockPanel();
        var kind = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        grid.Children.Add(new Border { Width = 36, Height = 40, CornerRadius = new CornerRadius(8), Background = (Brush)FindResource("Line"), Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock { Text = kind.Length > 4 ? kind[..4] : kind, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        DockPanel.SetDock(grid.Children[0], Dock.Left);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Button Act(string glyph, string name, Action act)
        {
            var b = new Button { Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 6, 8, 6), ToolTip = name,
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14 } };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{name} {info.Name}");
            b.Click += (_, _) =>
            {
                try { act(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { ComposerStatus.Text = ex.Message; }
            };
            return b;
        }
        actions.Children.Add(Act("", "Open", () =>
        {
            // Opening a program or script runs it. An agent wrote this file, so the user confirms first.
            if (Runnable(path) && DeckBox.Show(this, $"{info.Name} is a program or script. Opening it runs it on this PC.\n\nRun it?", "Run a file an agent made?",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }));
        actions.Children.Add(Act("", "Show in folder", () => Process.Start("explorer.exe", $"/select,\"{path}\"")));
        actions.Children.Add(Act("", "Save a copy", () =>
        {
            var save = new Microsoft.Win32.SaveFileDialog { FileName = info.Name };
            if (save.ShowDialog(this) != true) return;
            var target = save.FileName;
            // A video or a big export blocked the window for the whole copy; copy in the background and report when done.
            ComposerStatus.Text = $"Saving a copy of {info.Name}…";
            _ = Task.Run(() => File.Copy(path, target, true)).ContinueWith(t => ComposerStatus.Text = t.Exception?.GetBaseException().Message ?? $"Saved a copy to {target}.",
                TaskScheduler.FromCurrentSynchronizationContext());
        }));
        DockPanel.SetDock(actions, Dock.Right);
        grid.Children.Add(actions);
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = info.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path });
        name.Children.Add(new TextBlock { Text = Size(info.Exists ? info.Length : 0), Foreground = (Brush)FindResource("Muted"), FontSize = 12 });
        grid.Children.Add(name);
        return new Border { Child = grid, Background = (Brush)FindResource("Control"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 8, 10),
            Margin = new Thickness(0, 10, 8, 0), MinWidth = 280, MaxWidth = 420 };
    }

    internal static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} kB",
        < 1024L * 1024 * 1024 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB",
    };

    private const string HandOffHint = "To hand the user a finished file (document, audio, video, image, anything), save it on this PC and write its full path on its own line; AgentDeck shows it as a card with Open and Show in folder.\n";
}
