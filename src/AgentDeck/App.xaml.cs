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
            // WPF throws this inside its own resource lookup and swallows it (a DynamicResource read before its element joins a window). Not a failure.
            if (error.Exception is ResourceReferenceKeyNotFoundException && error.Exception.StackTrace?.Contains("FindResourceHelper") == true) return;
            ReportError(error.Exception);
        };
        // Failures on background tasks used to vanish; they go to errors.log and never close the app.
        TaskScheduler.UnobservedTaskException += (_, error) => { error.SetObserved(); LogError(error.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, error) => { if (error.ExceptionObject is Exception ex) LogError(ex); };
        // Software drawing puts every frame (scrolling, the Jarvis rings) on the CPU, so it is kept for PCs without a usable graphics card
        // (render tier 0: some VMs, Remote Desktop) and as an escape hatch for a driver that draws badly: AGENTDECK_SOFTWARE_RENDER=1.
        if (Environment.GetEnvironmentVariable("AGENTDECK_SOFTWARE_RENDER") == "1" || System.Windows.Media.RenderCapability.Tier >> 16 == 0)
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        ProcessJob.Start();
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
            _ = ((MainWindow)MainWindow).SetUpSecondBrainAsync();
            _ = Task.Run(() => PruneOldFiles(data, DateTime.UtcNow.AddDays(-30)));
            _ = AgentDeck.MainWindow.PrimeHardwareAsync();
        }
        catch (Exception ex)
        {
            DeckBox.Show(ex.Message, "AgentDeck startup", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    internal static string ErrorLog => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "errors.log");
    private static DateTime lastShown; private static string? lastMessage;

    internal static void LogError(Exception ex)
    {
        try
        {
            if (File.Exists(ErrorLog) && new FileInfo(ErrorLog).Length > 2 * 1024 * 1024) File.Move(ErrorLog, ErrorLog + ".old", true);
            File.AppendAllText(ErrorLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {TextSafety.Clean(ex.ToString())}\n\n");
        }
        catch (Exception log) when (log is IOException or UnauthorizedAccessException) { } // logging must never be the second failure
    }

    /// <summary>Plain words first, the technical line second, full detail in errors.log. The same error is not shown twice in a row.</summary>
    internal static void ReportError(Exception ex)
    {
        LogError(ex);
        var message = Friendly(ex);
        if (message == lastMessage && DateTime.Now - lastShown < TimeSpan.FromSeconds(10)) return;
        lastMessage = message; lastShown = DateTime.Now;
        var owner = Current?.MainWindow is { } main ? AgentDeck.MainWindow.LiveOwner(main) : null;
        if (owner is null) DeckBox.Show(message, "AgentDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        else DeckBox.Show(owner, message, "AgentDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    internal static string Friendly(Exception ex)
    {
        if (ex is AggregateException { InnerExceptions.Count: > 0 } many) ex = many.InnerExceptions[0];
        var what = ex switch
        {
            UnauthorizedAccessException => "Windows blocked access to a file or folder. Check that it is not open elsewhere and that you may change it.",
            IOException => "A file could not be read or written. It may be open in another program, or the disk may be full.",
            System.Net.Http.HttpRequestException or System.Net.Sockets.SocketException => "A network request did not go through. Check the connection and try again.",
            OperationCanceledException => "That took too long and was stopped. Try again.",
            System.ComponentModel.Win32Exception => "Windows could not start a program AgentDeck needs. Check that it is installed.",
            System.Text.Json.JsonException => "AgentDeck received data it could not read. Try again.",
            _ => "Something went wrong with that action. Nothing else was changed."
        };
        return what + "\n\nDetails: " + TextSafety.Clean(ex.Message) + "\n\nFull details are in " + ErrorLog;
    }

    /// <summary>Deletes AgentDeck's own leftovers older than the cutoff: browser screenshots no saved chat still shows and the text pulled
    /// out of attached PDFs (made again on the next send). Only these two kinds, only under AgentDeck's data folder, never a file the user picked.</summary>
    internal static int PruneOldFiles(string data, DateTime cutoffUtc)
    {
        var removed = 0;
        // Never follow a junction or symlink: a linked folder could point the delete at files outside AgentDeck's data.
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false, IgnoreInaccessible = true };
        HashSet<string>? shown = null;
        var chatsRead = false;
        foreach (var (folder, pattern, shots) in new[] { (Path.Combine(data, "browser-shots"), "*", true), (Path.Combine(data, "attachments"), "*.pdf.txt", false) })
        {
            try
            {
                if (!Directory.Exists(folder) || (new DirectoryInfo(folder).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                foreach (var file in Directory.EnumerateFiles(folder, pattern, options))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LastWriteTimeUtc >= cutoffUtc) continue;
                        // Screenshots are chat attachments: one an old chat still shows stays. Unreadable chats keep every screenshot.
                        if (shots)
                        {
                            if (!chatsRead) { shown = ShownFiles(data); chatsRead = true; }
                            if (shown is null || shown.Contains(info.Name)) continue;
                        }
                        info.Delete();
                        removed++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // in use: next start
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>Image file names every saved chat attaches or names, read once through its own connection. Null when the chats could not be read.</summary>
    private static HashSet<string>? ShownFiles(string data)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(data, "agentdeck.db");
        if (!File.Exists(file)) return names;
        try
        {
            using var chats = new DeckStore(file);
            foreach (var chat in chats.Load<List<Project>>("projects", []))
                foreach (var entry in chats.Load<List<Entry>>($"entries:{chat.Id}", []))
                {
                    foreach (var attachment in entry.Attachments ?? []) names.Add(Path.GetFileName(attachment.Path));
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(entry.Text ?? "", @"[\w.-]+\.png", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        names.Add(m.Value);
                }
            return names;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException) { return null; }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SecondBrainServices.StopSearch();
        store?.Dispose();
        desktopInstance?.ReleaseMutex(); desktopInstance?.Dispose();
        base.OnExit(e);
    }
}
