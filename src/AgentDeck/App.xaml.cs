using System.IO;
using System.Windows;

namespace AgentDeck;

public partial class App : Application
{
    internal bool IsTestHost { get; init; }
    private DeckStore? store;
    private Mutex? desktopInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (IsTestHost) return;
        if (e.Args is ["--mcp"])
        {
            Shutdown(DeckTools.RunMcp());
            return;
        }
        if (e.Args is ["--browser-proxy"])
        {
            Shutdown(Task.Run(BrowserProxy.RunAsync).GetAwaiter().GetResult());
            return;
        }
        if (e.Args is ["--transcribe", var wav, var output]) // voice self-test for the installed single-file build
        {
            try { System.IO.File.WriteAllText(output, Task.Run(() => AgentDeck.MainWindow.Transcribe(System.IO.File.ReadAllBytes(wav)[44..])).GetAwaiter().GetResult()); }
            catch (Exception ex) { System.IO.File.WriteAllText(output, "ERROR " + ex); }
            Shutdown(0);
            return;
        }
        // One failed click (a locked file, a busy clipboard) should say what went wrong, not close the app.
        DispatcherUnhandledException += (_, error) =>
        {
            error.Handled = true;
            MessageBox.Show(TextSafety.Clean(error.Exception.Message), "AgentDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        try
        {
            desktopInstance = new Mutex(true, "Local\\AgentDeck.Desktop." + Environment.UserName, out var first);
            if (!first) { desktopInstance.Dispose(); desktopInstance = null; Shutdown(0); return; }
            var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var data = Path.Combine(home, "AgentDeck");
            Directory.CreateDirectory(data);
            store = new DeckStore(Path.Combine(data, "agentdeck.db"));
            MainWindow = new MainWindow(store, data);
            MainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "AgentDeck startup", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        store?.Dispose();
        desktopInstance?.ReleaseMutex(); desktopInstance?.Dispose();
        base.OnExit(e);
    }
}
