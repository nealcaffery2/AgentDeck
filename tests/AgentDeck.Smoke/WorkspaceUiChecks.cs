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
        app.Shutdown();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
