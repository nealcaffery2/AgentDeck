using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AgentDeck;

// First-run tour: six short steps, space themed. Replay it from Help or Settings.
public partial class MainWindow
{
    internal sealed record TourStep(string Kicker, string Title, string Body, Func<FrameworkElement?>? Extra = null);

    internal TourStep[] TourSteps() =>
    [
        new("WELCOME ABOARD", "Hop on deck.",
            "AgentDeck puts Codex, Claude Code, Ollama and Hermes on one bridge. You give the mission. Your crew does the work."),
        new("PRE-FLIGHT CHECK", "Engines.",
            "You need one engine to fly. Ollama is free and runs on this PC. Add the others when you want more power.", PreflightList),
        new("YOUR CREW", "Chats and agents live on the left.",
            "Press + to start a chat, open a project folder, or hire an agent. A blue dot means someone answered you. Right-click a chat to pick who works on it."),
        new("MISSION CONTROL", "Type the mission. Press Enter.",
            "Smart routing picks the right engine for the job. Type / for commands like /compact and /finish. Type @ to bring in a connector like Gmail or GitHub."),
        new("COMMS", "Plug in your tools.",
            "Composio is on board: 1,000+ apps like Gmail, Slack and GitHub. Sign in once, no keys to copy. The right panel shows what the agent used, changed and handed you.", ComposioSignIn),
        new("T-MINUS ZERO", "Ready for launch.",
            "Pick a look and go. Replay this tour any time from Help.", ThemePicker),
    ];

    private FrameworkElement PreflightList()
    {
        var list = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        (string Name, bool Ready, string Url)[] engines =
        [
            ("Ollama  ·  free, local", ToolPath.Find("ollama") is not null, "https://ollama.com/download"),
            ("Codex", ToolPath.Find("codex") is not null, "https://developers.openai.com/codex/cli"),
            ("Claude Code", ToolPath.Find("claude") is not null, "https://claude.com/claude-code"),
            ("Hermes", ToolPath.Find("hermes") is not null, "https://hermes-agent.nousresearch.com"),
        ];
        foreach (var (name, ready, url) in engines)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var state = new TextBlock { Text = ready ? "Ready" : "Get it", FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                Foreground = ready ? TourAccent : Brushes.White, Cursor = ready ? null : Cursors.Hand, TextDecorations = ready ? null : TextDecorations.Underline };
            if (!ready) state.MouseLeftButtonUp += (_, _) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            DockPanel.SetDock(state, Dock.Right);
            row.Children.Add(state);
            row.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = ready ? TourAccent : new SolidColorBrush(Color.FromRgb(0x5A, 0x63, 0x8A)), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = name, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(row);
        }
        return list;
    }

    private FrameworkElement ComposioSignIn()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        var button = new Button { Content = "Sign in to Composio", Padding = new Thickness(14, 8, 14, 8), MinHeight = 40, HorizontalAlignment = HorizontalAlignment.Left };
        var status = new TextBlock { Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        button.Click += async (_, _) => await SignInConnector("composio", Connectors.All.First(c => c.Id == "composio").SignIn!, button, status, null);
        panel.Children.Add(button);
        panel.Children.Add(status);
        return panel;
    }

    private FrameworkElement ThemePicker()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var theme in new[] { "Space", "AgentDeck", "Codex", "Claude" })
        {
            var b = new Button { Content = theme, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0), MinHeight = 40 };
            b.Click += (_, _) =>
            {
                settings = settings with { Theme = theme };
                store.Save("settings", settings);
                ApplyAppearance();
            };
            row.Children.Add(b);
        }
        return row;
    }

    private static readonly SolidColorBrush TourAccent = new(Color.FromRgb(0x8F, 0xD3, 0xFF));

    internal void ShowTour()
    {
        var steps = TourSteps();
        var index = 0;
        var sky = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var random = new Random(7); // same sky every time
        for (var i = 0; i < 140; i++)
        {
            var size = random.NextDouble() < 0.12 ? 2.4 : 1.2;
            var star = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.25 + random.NextDouble() * 0.6 };
            Canvas.SetLeft(star, random.NextDouble() * 760);
            Canvas.SetTop(star, random.NextDouble() * 520);
            sky.Children.Add(star);
        }
        var kicker = new TextBlock { Foreground = TourAccent, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
        var title = new TextBlock { Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var body = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xC4, 0xCB, 0xE8)), FontSize = 15, LineHeight = 23, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var extra = new ContentControl();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var skip = new Button { Content = "Skip tour", Style = (Style)FindResource("QuietButton"), Foreground = Brushes.White, Padding = new Thickness(12, 8, 12, 8) };
        var back = new Button { Content = "Back", Style = (Style)FindResource("QuietButton"), Foreground = Brushes.White, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(8, 0, 0, 0) };
        var next = new Button { Padding = new Thickness(22, 10, 22, 10), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, FontWeight = FontWeights.SemiBold,
            Background = TourAccent, Foreground = new SolidColorBrush(Color.FromRgb(0x07, 0x0B, 0x1A)), BorderBrush = TourAccent };
        var footer = new DockPanel { Margin = new Thickness(0, 28, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(skip);
        buttons.Children.Add(back);
        buttons.Children.Add(next);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(dots);
        var content = new DockPanel { Margin = new Thickness(48, 44, 48, 36) };
        DockPanel.SetDock(footer, Dock.Bottom);
        content.Children.Add(footer);
        var words = new StackPanel();
        words.Children.Add(kicker);
        words.Children.Add(title);
        words.Children.Add(body);
        words.Children.Add(extra);
        content.Children.Add(words);
        var root = new Grid
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x05, 0x07, 0x14), Color.FromRgb(0x14, 0x12, 0x33), 60),
            Children = { sky, content },
        };
        var dialog = new Window
        {
            Owner = LiveOwner(this), Width = 760, Height = 520, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Title = "Welcome to AgentDeck",
            Content = new Border { Child = root, BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x33, 0x58)), BorderThickness = new Thickness(1) },
        };
        void Show()
        {
            var step = steps[index];
            kicker.Text = $"{step.Kicker}  ·  {index + 1} OF {steps.Length}";
            title.Text = step.Title;
            body.Text = step.Body;
            extra.Content = step.Extra?.Invoke();
            back.Visibility = index == 0 ? Visibility.Collapsed : Visibility.Visible;
            skip.Visibility = index == steps.Length - 1 ? Visibility.Collapsed : Visibility.Visible;
            next.Content = index == 0 ? "Let's go" : index == steps.Length - 1 ? "Launch" : "Next";
            dots.Children.Clear();
            for (var i = 0; i < steps.Length; i++)
                dots.Children.Add(new Ellipse { Width = i == index ? 18 : 6, Height = 6, Margin = new Thickness(0, 0, 6, 0),
                    Fill = i == index ? TourAccent : new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)) });
        }
        next.Click += (_, _) => { if (index == steps.Length - 1) dialog.Close(); else { index++; Show(); } };
        back.Click += (_, _) => { if (index > 0) { index--; Show(); } };
        skip.Click += (_, _) => dialog.Close();
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) dialog.Close();
            else if (e.Key == Key.Right && index < steps.Length - 1) { index++; Show(); }
            else if (e.Key == Key.Left && index > 0) { index--; Show(); }
        };
        root.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) dialog.DragMove(); };
        Show();
        store.Save("tour-done", true);
        dialog.ShowDialog();
    }
}
