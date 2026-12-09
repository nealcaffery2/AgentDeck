using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgentDeck;

internal static class WorkspaceUiChecks
{
    public static void Run()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWorkspace(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException("Workspace UI checks failed.", failure);
    }

    private static void CheckWorkspace()
    {
        var app = new App();
        app.InitializeComponent();
        var folder = Path.Combine(Path.GetTempPath(), "AgentDeck-ui-smoke", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        using var store = new DeckStore(Path.Combine(folder, "test.db"));
        store.Save("settings", new Settings(SetupComplete: true));
        var window = new MainWindow(store, folder);
        var expected = new Dictionary<string, string>
        {
            ["Canvas"] = "#FF141719", ["Panel"] = "#FF1B2022", ["Control"] = "#FF272E31",
            ["Line"] = "#FF384145", ["Text"] = "#FFE7EFEC", ["Muted"] = "#FFA6B5B1", ["Mint"] = "#FF91E6BC"
        };
        foreach (var (key, color) in expected)
            Require(((SolidColorBrush)app.FindResource(key)).Color.ToString() == color, $"Existing {key} palette value preserved");
        Require(((FrameworkElement)window.FindName("WelcomePanel")).Visibility == Visibility.Visible, "New conversation has guidance");
        var root = (FrameworkElement)window.Content;
        foreach (var width in new[] { 960d, 1320d })
        {
            root.Measure(new Size(width, 760));
            root.Arrange(new Rect(0, 0, width, 760));
            root.UpdateLayout();
            var prompt = (TextBox)window.FindName("Prompt");
            var run = (Button)window.FindName("RunButton");
            var mode = (ComboBox)window.FindName("RunMode");
            mode.ApplyTemplate();
            Require(prompt.ActualWidth >= 160, $"Prompt remains usable at {width} DIP");
            Require(run.TranslatePoint(new Point(run.ActualWidth, run.ActualHeight), root).X <= width,
                $"Primary action fits at {width} DIP");
            Require(mode.Template.FindName("PART_Popup", mode) is System.Windows.Controls.Primitives.Popup,
                "Mode picker keeps its required popup part");
            Require(mode.Focusable && prompt.Focusable && run.Focusable, "Primary controls remain keyboard focusable");
        }
        window.Close();
        store.Save("entries:general", new List<Entry> { new("Ollama", "Existing saved conversation", []) });
        var restored = new MainWindow(store, folder);
        Require(((FrameworkElement)restored.FindName("WelcomePanel")).Visibility == Visibility.Collapsed,
            "Guidance does not cover restored conversation");
        Require(((StackPanel)restored.FindName("Conversation")).Children.Count == 1, "Saved conversation still renders");
        restored.Close();
        CheckUsagePanel(store, folder);
        app.Shutdown();
    }

    // Seeds sample limits and runs, renders the usage card, and checks it lists all three sources.
    private static void CheckUsagePanel(DeckStore store, string folder)
    {
        var now = DateTimeOffset.Now;
        store.Save("assignments", new List<Assignment>
        {
            new(now.AddHours(-2), Agent.Codex, 1, true, 48_200, 3_900), new(now.AddHours(-1), Agent.Codex, 1, true, 21_000, 2_100),
            new(now.AddHours(-3), Agent.Claude, 1, true, 12_400, 1_800), new(now.AddMinutes(-30), Agent.Ollama, 2, true, 6_300, 900),
        });
        store.Save("claude-limits", new Dictionary<string, LimitWindow>
        {
            ["five_hour"] = new("5-hour limit", 9, now.AddHours(3)), ["seven_day"] = new("Weekly · all models", 2, now.AddDays(2)),
        });
        ClaudeClient.Limits.Clear();
        var window = new MainWindow(store, folder);
        typeof(MainWindow).GetField("codexUsage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, ((string, LimitWindow[], DateTimeOffset)?)("plus", [new("5-hour limit", 41, now.AddHours(2)), new("Weekly limit", 93, now.AddDays(4))], now));
        window.GetType().GetMethod("RenderUsage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
        var card = (FrameworkElement)((System.Windows.Controls.Primitives.Popup)window.FindName("UsagePopup")).Child;
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
        var rows = (StackPanel)window.FindName("UsageRows");
        Require(rows.Children.Count == 3, "Usage panel lists Claude, Codex and local models");
        Require(card.DesiredSize.Width <= 400, "Usage card fits beside the header at the 960 DIP minimum");
        Require(((Button)window.FindName("UsageButton")).Content as string == "Usage · Codex 93%", "Usage button shows the highest Codex limit");
        if (Environment.GetEnvironmentVariable("AGENTDECK_USAGE_PNG") is { Length: > 0 } png)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(card.ActualWidth * 2), (int)(card.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var dc = backdrop.RenderOpen())
                dc.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, new Rect(card.RenderSize));
            bitmap.Render(backdrop);
            bitmap.Render(card);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(png);
            encoder.Save(file);
        }
        window.Close();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
