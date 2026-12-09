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
    private readonly List<ActivityItem> runActivity = [];
    internal readonly List<ActivityItem> sessionActivity = [];
    private TextBlock? activityLine;

    private void InitChat() => AgentActivity.Used += item => Dispatcher.InvokeAsync(() => OnActivity(item));

    internal void OnActivity(ActivityItem item)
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

    // Copy and reply under each message; faint until the pointer is over the message.
    private FrameworkElement MessageActions(Entry entry, HorizontalAlignment side)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = side, Margin = new Thickness(10, 4, 10, 0), Opacity = 0.35 };
        Button Icon(string glyph, string name, Action act)
        {
            var b = new Button { Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4), MinHeight = 28, ToolTip = name,
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13 } };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => act();
            return b;
        }
        bar.Children.Add(Icon("", "Copy", () =>
        {
            Clipboard.SetText(TextSafety.Answer(entry.Text));
            ComposerStatus.Text = "Copied.";
        }));
        bar.Children.Add(Icon("", "Reply", () => ReplyTo(entry)));
        return bar;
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

    internal static string[] HandedFiles(string text) =>
        FilePaths().Matches(text).Select(m => m.Value.TrimEnd('.', ',', ')', ';')).Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).Take(8).ToArray();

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
            Child = new TextBlock { Text = kind.Length > 4 ? kind[..4] : kind, FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted"),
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
        actions.Children.Add(Act("", "Open", () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })));
        actions.Children.Add(Act("", "Show in folder", () => Process.Start("explorer.exe", $"/select,\"{path}\"")));
        actions.Children.Add(Act("", "Save a copy", () =>
        {
            var save = new Microsoft.Win32.SaveFileDialog { FileName = info.Name };
            if (save.ShowDialog(this) == true) File.Copy(path, save.FileName, true);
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
