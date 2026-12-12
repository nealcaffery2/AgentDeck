using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using AgentDeck;

// Jarvis: wake on his name (and only his name), clean up what was said, and read replies aloud without markdown.
internal static class JarvisChecks
{
    public static void Run(string folder)
    {
        Require(MainWindow.SpokenCommand(" Hey Jarvis, what's on my calendar today?") == "what's on my calendar today", "Jarvis drops his wake name from the command");
        Require(MainWindow.SpokenCommand("[BLANK_AUDIO]") == "" && MainWindow.SpokenCommand("Jarvis.") == "", "Silence or just his name is not a command");
        Require(MainWindow.SpokenCommand("Open the Jarvis settings") == "Open the Jarvis settings", "His name in the middle of a request stays in it");
        var spoken = MainWindow.Spoken("## Done\n- **Pushed** to `main`\n- See [the PR](https://github.com/x/y/pull/1)\n```cs\nvar x = 1;\n```");
        Require(!spoken.Contains('#') && !spoken.Contains('*') && !spoken.Contains('`') && !spoken.Contains("https") && spoken.Contains("Pushed to main") && spoken.Contains("the PR") && spoken.Contains("code on screen"),
            "Replies are read without markdown, links or code");
        var longReply = MainWindow.Spoken(string.Concat(Enumerable.Repeat("This is one finished sentence about the work. ", 40)));
        Require(longReply.Length < 700 && longReply.EndsWith("The rest is on screen."), "Long replies are cut at a sentence and point to the screen");
        Require(MainWindow.Rms(new byte[3200], 3200) == 0 && MainWindow.Rms([0xFF, 0x7F, 0xFF, 0x7F], 4) > 0.99, "Mic level reads silence as 0 and full scale as 1");
        Require(new Settings().Jarvis == false && new Settings().JarvisVoice == "bm_george", "Jarvis is off until turned on, with George's voice");

        // The real wake recognizer, fed spoken audio files instead of the mic.
        var english = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
        if (english is null) { Console.WriteLine("SKIP: no English Windows speech recognizer, wake word not exercised"); }
        else
        {
            RecognitionResult? Hear(string words)
            {
                var wav = Path.Combine(folder, "jarvis-" + Math.Abs(words.GetHashCode()) + ".wav");
                using (var voice = new SpeechSynthesizer()) { voice.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono)); voice.Speak(words); }
                using var engine = MainWindow.WakeEngine(english);
                engine.SetInputToWaveFile(wav);
                return engine.Recognize();
            }
            Require(Hear("Hey Jarvis") is { } hey && MainWindow.IsWake(hey), "\"Hey Jarvis\" wakes him");
            Require(Hear("Jarvis") is { } name && MainWindow.IsWake(name), "\"Jarvis\" on its own wakes him");
            var withCommand = Hear("Jarvis, check my email and summarize anything important from today");
            Require(withCommand is not null && MainWindow.IsWake(withCommand) && MainWindow.WakeAudio(withCommand.Audio) is { Length: > 16000 }, "\"Jarvis, <request>\" in one breath wakes him and keeps the request audio");
            foreach (var other in new[] { "Please pass me the salt and pepper", "The weather is nice today in San Antonio", "Can you send the contract over by Friday" })
                Require(Hear(other) is not { } r || !MainWindow.IsWake(r), $"Other speech does not wake him: \"{other}\"");
        }

        string Source(string file) => File.ReadAllText(RoutingIntentChecks.SourceFile(file));
        var jarvis = Source("MainWindow.Jarvis.cs");
        Require(jarvis.Contains("AgentPick.SelectedItem = SmartRouting") && jarvis.Contains("await SubmitAsync();"), "Spoken requests go through smart routing like a typed message");
        Require(Source("MainWindow.xaml").Contains("x:Name=\"JarvisButton\" Visibility=\"Collapsed\"") && Source("MainWindow.Composer.cs").Contains("ApplyJarvis();")
            && Source("MainWindow.Settings.cs").Contains("Page(\"Jarvis\""), "Jarvis button, startup and Settings page are wired");
        Require(Source("AgentDeck.csproj").Contains(@"voices\bm_*.npy"), "Only Jarvis's British voices ship in the installer");
    }

    // Opt-in (--jarvis-live <folder>): real Kokoro voice, real Whisper and a real smart-routed run on this PC, with HUD screenshots.
    public static void Live(string shots)
    {
        var folder = Path.Combine(Path.GetTempPath(), "agentdeck-jarvis-live-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder); Directory.CreateDirectory(shots);
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); // as on the app's UI thread
        if (System.Windows.Application.Current is null) { var app = new App { IsTestHost = true, ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; app.InitializeComponent(); }
        // A copy of this PC's real profile (providers, agents, routing), so the request routes exactly as it would for you.
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "agentdeck.db");
        foreach (var part in new[] { "", "-wal", "-shm" }) if (File.Exists(real + part)) File.Copy(real + part, Path.Combine(folder, "live.db" + part));
        using var store = new DeckStore(Path.Combine(folder, "live.db"));
        store.Save("settings", store.Load("settings", new Settings()) with { Jarvis = true });
        store.Save("projects", store.Load<List<Project>>("projects", []).Prepend(new("jarvis-live", "Jarvis live", null, "General")).ToList());
        Console.WriteLine("live: creating window"); var window = new MainWindow(store, folder);
        window.Show(); Console.WriteLine("live: window shown");
        var list = (System.Windows.Controls.ListBox)window.FindName("ProjectsList");
        list.SelectedItem = list.Items.Cast<object>().FirstOrDefault(i => i is Project { Id: "jarvis-live" }) ?? list.SelectedItem;
        Console.WriteLine("live: chat " + (list.SelectedItem as Project)?.Name);
        void Pump(Task task)
        {
            while (!task.IsCompleted)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Thread.Sleep(15);
            }
            task.GetAwaiter().GetResult();
        }
        System.Windows.Window? Hud() => (System.Windows.Window?)typeof(MainWindow).GetField("jarvisUi", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window);
        void Shot(System.Windows.Window w, string name)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render((System.Windows.Media.Visual)w.Content);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(shots, name + ".png")); png.Save(file);
        }
        string Status() => ((System.Windows.Controls.TextBlock)window.FindName("ComposerStatus")).Text;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var load = window.LoadVoiceForCheck();
        new Thread(() => { while (true) { Thread.Sleep(3000); Console.WriteLine($"live: voice task {load.Status} after {watch.ElapsedMilliseconds} ms"); if (load.IsCompleted) return; } }) { IsBackground = true }.Start();
        Pump(load);
        Console.WriteLine($"Kokoro ready in {watch.ElapsedMilliseconds} ms; status: {Status()}");
        watch.Restart();
        Pump(window.SayAsync("Good evening. All systems are online, and the deck is standing by."));
        Console.WriteLine($"Greeting spoken in {watch.ElapsedMilliseconds} ms; status: {Status()}");
        Shot(Hud()!, "jarvis-greeting");
        var wav = Path.Combine(folder, "ask.wav");
        using (var voice = new SpeechSynthesizer()) { voice.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono)); voice.Speak("Jarvis, what is two plus two? Answer with just the number."); }
        var english = SpeechRecognitionEngine.InstalledRecognizers().First(r => r.Culture.TwoLetterISOLanguageName == "en");
        using var engine = MainWindow.WakeEngine(english);
        engine.SetInputToWaveFile(wav);
        var heard = engine.Recognize();
        Require(heard is not null && MainWindow.IsWake(heard), "Live: the spoken request wakes Jarvis");
        watch.Restart();
        var ask = window.WakeAsync(MainWindow.WakeAudio(heard!.Audio));
        var shotTaken = false;
        var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        poll.Tick += (_, _) => {
            foreach (var extra in System.Windows.Application.Current!.Windows.Cast<System.Windows.Window>().Where(w => w is not MainWindow and not JarvisPanel).ToArray()) { Console.WriteLine("live: closing first-run window " + extra.Title); extra.Close(); } if (!shotTaken && Hud() is { } h && ((JarvisPanel)h).Current == "Thinking") { Shot(h, "jarvis-thinking"); shotTaken = true; } };
        poll.Start();
        var started = DateTime.Now;
        var report = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        report.Tick += (_, _) =>
        {
            var windows = string.Join(" | ", System.Windows.Application.Current!.Windows.Cast<System.Windows.Window>().Select(w => w.GetType().Name + ":" + w.Title));
            Console.WriteLine($"live: {(DateTime.Now - started).TotalSeconds:0}s status='{Status()}' hud={(Hud() as JarvisPanel)?.Current} windows={windows}");
            if (DateTime.Now - started > TimeSpan.FromMinutes(3)) { Console.WriteLine("live: giving up, cancelling the run"); window.GetType().GetMethod("CancelTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [null, null]); }
        };
        report.Start();
        Pump(ask);
        poll.Stop(); report.Stop();
        Console.WriteLine($"Request answered and spoken in {watch.ElapsedMilliseconds} ms; status: {Status()}");
        if (Hud() is { } last) Shot(last, "jarvis-answer");
        Shot(window, "jarvis-main");
        var log = (System.Collections.IList)typeof(MainWindow).GetField("entries", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
        foreach (var entry in log.Cast<object>().TakeLast(4)) Console.WriteLine("ENTRY: " + entry.GetType().GetProperty("Author")!.GetValue(entry) + ": " + entry.GetType().GetProperty("Text")!.GetValue(entry));
        window.Close();
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
