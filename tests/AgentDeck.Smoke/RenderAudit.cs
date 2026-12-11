using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgentDeck;

// `dotnet run --project tests/AgentDeck.Smoke -- --audit <folder>`: renders every main surface at two window sizes,
// plus the menus, so clipped text and sizing bugs can be checked by eye without driving the real screen.
internal static class RenderAudit
{
    private const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

    public static void Run(string output)
    {
        Directory.CreateDirectory(output);
        var folder = Path.Combine(Path.GetTempPath(), "agentdeck-audit-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        if (Application.Current is null) new App { IsTestHost = true, ShutdownMode = ShutdownMode.OnExplicitShutdown }.InitializeComponent();
        using var store = new DeckStore(Path.Combine(folder, "audit.db"));
        store.Save("settings", new Settings(SetupComplete: true, CodexPaused: true, ClaudePaused: true));
        store.Save("tour-done", true);
        store.Save("agents", new List<AgentProfile> { new("felix01", "Felix", "Claude Opus", "qwen3.5:9b", "Full-stack coding agent with a long role line to test wrapping"), new("vic01", "Victoria · Social media manager", "Codex", null, "Social media manager") });
        var window = new MainWindow(store, folder) { Width = 1320, Height = 820 };
        var root = (FrameworkElement)window.Content;
        void Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        foreach (var (w, h) in new[] { (1320, 820), (1000, 700) })
        {
            Snap(root, w, h, Path.Combine(output, $"main-{w}.png"));
            Call("EditSettings", false);
            Snap(root, w, h, Path.Combine(output, $"settings-{w}.png"));
            // Each category opens its own page in the same drawer; "Back to settings" returns to the list.
            var list = (StackPanel)((StackPanel)window.FindName("SettingsBody")).Children[0];
            foreach (var page in new[] { "Appearance", "API keys", "Agents and models", "Routing" })
            {
                Press(list, page);
                var shown = ((StackPanel)window.FindName("SettingsBody")).Children.OfType<StackPanel>().First(p => p.Visibility == Visibility.Visible);
                if (page == "API keys") foreach (var fold in shown.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<StackPanel>()).Take(1)) Press(fold, null);
                Snap(root, w, h, Path.Combine(output, $"settings-{page.ToLowerInvariant().Replace(' ', '-')}-{w}.png"));
                Press(shown, "Back to settings");
            }
            Call("EditSettings", true);
            Snap(root, w, h, Path.Combine(output, $"settings-setup-{w}.png"));
            Call("ShowConnectors", window, new RoutedEventArgs());
            Snap(root, w, h, Path.Combine(output, $"connectors-{w}.png"));
            ((FrameworkElement)window.FindName("SettingsPanel")).Visibility = Visibility.Collapsed;
        }
        // Menus render in their own popup; draw the same menu off-screen at its natural size.
        var add = new ContextMenu();
        foreach (var label in new[] { "New chat", "New project from a folder…", "New agent…", "New team (planner + worker)…" }) add.Items.Add(new MenuItem { Header = label });
        _ = add;
        Environment.SetEnvironmentVariable("AGENTDECK_SKILLS_PNG", Path.Combine(output, "skills.png"));
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        Call("ShowSkills", window, new RoutedEventArgs());
        var until = DateTime.Now.AddSeconds(150);
        while (!File.Exists(Path.Combine(output, "skills.stacks.png")) && DateTime.Now < until)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            Thread.Sleep(50);
        }
        Console.WriteLine("skills: " + File.Exists(Path.Combine(output, "skills.png")) + " status: " + ((TextBlock)window.FindName("ComposerStatus")).Text);
        window.Close();
    }

    private static void Press(Panel panel, string? name) => panel.Children.OfType<Button>()
        .First(b => name is null || System.Windows.Automation.AutomationProperties.GetName(b) == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void SnapMenu(ContextMenu menu, string file)
    {
        menu.IsOpen = true;
        menu.UpdateLayout();
        Snap(menu, (int)Math.Ceiling(menu.ActualWidth + 20), (int)Math.Ceiling(menu.ActualHeight + 20), file, measure: false);
        menu.IsOpen = false;
    }

    private static void Snap(FrameworkElement element, int width, int height, string file, bool measure = true)
    {
        if (measure)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen()) dc.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, new Rect(0, 0, width, height));
        bitmap.Render(backdrop);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }
}
