using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentDeck;

internal static class WorkspaceUiChecks
{
    public static void Run(bool sendLocal, bool browserLocal)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWorkspace(sendLocal, browserLocal); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException($"Workspace UI checks failed: {failure.Message}", failure);
    }

    private static void CheckWorkspace(bool sendLocal, bool browserLocal)
    {
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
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
        Require(MainWindow.ReplyWordEnd("Hello there", 0) == 0 &&
            MainWindow.ReplyWordEnd("Hello there", 1) == 6 &&
            MainWindow.ReplyWordEnd("Hello there", 11) == 11 &&
            MainWindow.ReplyWordEnd("", 0) == 0 &&
            MainWindow.ReplyWordEnd("abcdefghijklmnop", 1) == 9,
            "Reply typing handles a zero-character first frame and keeps word snapping bounded");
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
        CheckChatAndSettings(store, folder);
        CheckAgentsAndModels(store, folder);
        CheckUsagePanel(store, folder);
        if (sendLocal) CheckLocalComposer(folder);
        if (browserLocal) CheckLiveBrowser(folder);
        app.Shutdown();
    }

    // Chat bubbles align by author; Settings opens as an in-window panel and Escape closes it.
    private static void CheckLiveBrowser(string folder)
    {
        var data = Path.Combine(folder, "browser-live");
        Directory.CreateDirectory(data);
        using var store = new DeckStore(Path.Combine(data, "test.db"));
        store.Save("settings", new Settings(CodexPaused: true, LocalPaused: true, SetupComplete: true, UpdateNotify: false));
        var window = new MainWindow(store, data)
        {
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -15000, Top = -15000,
        };
        var frame = new DispatcherFrame();
        Exception? failure = null;
        async Task ExerciseTabs()
        {
            window.Show();
            window.ShowTool("Browser", false);
            var first = await BrowserDriver.Open!().WaitAsync(TimeSpan.FromSeconds(15));
            await ShowPage(first, "First page");
            window.NewBrowserTab();
            var second = await BrowserDriver.Open!().WaitAsync(TimeSpan.FromSeconds(15));
            await ShowPage(second, "Second page");
            Require(!ReferenceEquals(first, second) && first.CoreWebView2.DocumentTitle == "First page" &&
                second.CoreWebView2.DocumentTitle == "Second page", "Live WebView2 tabs navigate independently");
            window.ShowTool("Files", false);
            window.ShowTool("Browser", false);
            Require(window.SwitchBrowserTab(0) && ReferenceEquals(await BrowserDriver.Open!(), first) &&
                first.CoreWebView2.DocumentTitle == "First page", "Live browser tab survives switching workspace tools");
            window.CloseBrowserTab(0);
            Require(ReferenceEquals(await BrowserDriver.Open!(), second) && second.CoreWebView2.DocumentTitle == "Second page",
                "Closing a live browser tab preserves its neighbor");
        }

        static async Task ShowPage(Microsoft.Web.WebView2.Wpf.WebView2 web, string title)
        {
            var core = web.CoreWebView2;
            var complete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Loaded(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args) =>
                complete.TrySetResult(args.IsSuccess);
            core.NavigationCompleted += Loaded;
            try
            {
                core.NavigateToString($"<!doctype html><title>{title}</title><p>AgentDeck tab fixture</p>");
                Require(await complete.Task.WaitAsync(TimeSpan.FromSeconds(10)), $"Live browser loads {title}");
            }
            finally { core.NavigationCompleted -= Loaded; }
        }

        window.Dispatcher.BeginInvoke(new Action(async () =>
        {
            try { await ExerciseTabs(); }
            catch (Exception ex) { failure = ex; }
            finally { frame.Continue = false; }
        }));
        Dispatcher.PushFrame(frame);
        window.Close();
        if (failure is not null) throw new InvalidOperationException("Live browser checks failed.", failure);
    }

    private static void CheckLocalComposer(string folder)
    {
        const string model = "qwen3.5:4b";
        using var store = new DeckStore(Path.Combine(folder, "composer-live.db"));
        store.Save("settings", new Settings(CodexPaused: true, Mode: "Local-first", LocalModel: model,
            SetupComplete: true, AutoSkills: false, UpdateNotify: false));
        store.Save("notify", new NotifySettings(Sounds: false, Flash: false));
        var window = new MainWindow(store, folder);
        typeof(MainWindow).GetField("roster", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, new Roster(false, false, [new LocalModel(model, ["completion"])]));
        var prompt = (TextBox)window.FindName("Prompt");
        var send = (Button)window.FindName("RunButton");
        var status = (TextBlock)window.FindName("ExecutionStatus");
        var composerStatus = (TextBlock)window.FindName("ComposerStatus");
        var frame = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(90);
        var check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        check.Tick += (_, _) =>
        {
            if (status.Text is "Completed" or "Failed" or "Cancelled or timed out" ||
                send.IsEnabled && composerStatus.Text.Length > 0 || DateTime.UtcNow >= deadline)
                frame.Continue = false;
        };
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            prompt.Text = "Reply with only the word MINT.";
            send.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }));
        check.Start();
        Dispatcher.PushFrame(frame);
        check.Stop();
        var saved = store.Load<List<Entry>>("entries:general", []);
        var result = saved.LastOrDefault();
        Require(status.Text == "Completed" && result is { Model: "Ollama · qwen3.5:4b" } &&
            result.Text.Contains("MINT", StringComparison.OrdinalIgnoreCase),
            $"The desktop composer completes and saves a real local reply (status: {status.Text}, composer: {composerStatus.Text}, last entry: {result?.Author}, detail: {result?.Text})");
        window.Close();
    }

    private static void CheckAgentsAndModels(DeckStore store, string folder)
    {
        var pc = new Hardware(32, 12, "Test GPU");
        using var tree = System.Text.Json.JsonDocument.Parse("""
            [{"path":"Qwen3-8B-Q8_0.gguf","size":8700000000},{"path":"Qwen3-8B-Q4_K_M.gguf","size":5000000000},{"path":"mmproj-F16.gguf","size":900000000},
             {"path":"big/Big-Q4_K_M-00001-of-00002.gguf","size":9000000000},{"path":"big/Big-Q4_K_M-00002-of-00002.gguf","size":9000000000},{"path":"q5_k_m/m-q5_k_m-00001-of-00002.gguf","size":3000000000},{"path":"m-q5_k_m.gguf","size":5900000000},{"path":"README.md","size":10}]
            """);
        var quants = MainWindow.Quants(tree.RootElement);
        Require(quants.Length == 3 && quants.Single(q => q.Tag == "Q4_K_M").Bytes == 5_000_000_000 && quants.Single(q => q.Tag == "Q5_K_M").Bytes == 5_900_000_000 && quants.All(q => q.Tag != "F16"),
            "GGUF quants are grouped by tag, split files add up, vision projectors are skipped");
        Require(MainWindow.BestQuant([new("Q8_0", 8_700_000_000), new("Q4_K_M", 5_000_000_000)], pc)!.Tag == "Q8_0"
            && MainWindow.Fit(8_700_000_000, pc) == "Runs on your GPU" && MainWindow.Fit(16_000_000_000, pc) == "Fits in RAM (slower, CPU)"
            && MainWindow.Fit(40_000_000_000, pc) == "Too big for this PC", "Model fit picks the best quant that runs on the GPU, then RAM, then too big");

        var md = Markdown.Render("Send the **Hugging Face model link** and `nvidia-smi`" + Environment.NewLine + "- **RAM** size", System.Windows.Media.Brushes.Black);
        var mdInlines = md.Blocks.OfType<System.Windows.Documents.Paragraph>().SelectMany(p => p.Inlines).ToArray();
        Require(mdInlines.OfType<System.Windows.Documents.Bold>().Count() == 2 && !new System.Windows.Documents.TextRange(md.ContentStart, md.ContentEnd).Text.Contains("**"),
            "Replies render **bold**, inline code and bullets instead of raw asterisks");
        if (Environment.GetEnvironmentVariable("AGENTDECK_LIVE_HF") is not null)
        {
            var live = MainWindow.SearchModels("coder", MainWindow.DetectHardware(), CancellationToken.None).GetAwaiter().GetResult();
            foreach (var pick in live.Take(6)) Console.WriteLine($"LIVE {pick.Fit} | {pick.Repo} | {pick.Quant?.Tag} {pick.Quant?.Bytes / 1073741824.0:0.0} GB");
            Require(live.Length > 0 && live[0].Quant is not null, "Live Hugging Face search returns sized models");
        }
        var felix = new AgentProfile("felix01", "Felix", "Claude Opus", "qwen3.5:9b", "Full-stack coding agent");
        store.Save("agents", new List<AgentProfile> { felix });
        store.Save("active-agent", "Felix");
        store.Save("settings", new Settings(ClaudePaused: false, ClaudeCreditsOff: true, SetupComplete: true));
        Directory.CreateDirectory(Path.Combine(folder, "agents", "felix01"));
        File.WriteAllText(Path.Combine(folder, "agents", "felix01", "SOUL.md"), "Ship small changes.");
        File.WriteAllText(Path.Combine(folder, "agents", "felix01", "MEMORY.md"), "# Memory\n");
        var window = new MainWindow(store, folder);
        typeof(MainWindow).GetField("roster", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, new Roster(true, true, [new LocalModel("qwen3.5:9b", ["completion", "tools"])]));
        var rows = ((StackPanel)window.FindName("AgentProfiles")).Children.OfType<Button>().ToArray();
        Require(rows.Length == 1 && window.ActiveAgent == felix && ((ComboBox)window.FindName("AgentPick")).Items.Cast<string>().Take(3).SequenceEqual(new[] { MainWindow.SmartRouting, "Felix", "Claude Opus" }),
            "Agents list shows Felix with an avatar row, and the composer picker offers smart routing or Felix");
        var delegated = false;
        var route = window.AgentRoute(felix, false, ref delegated);
        Require(route.Agent == Agent.Claude && route.Model?.Name == "qwen3.5:9b" && delegated && MainWindow.ClaudeModel(felix) == "opus",
            "Felix thinks with Claude Opus and hands work to his Qwen worker");
        var solo = felix with { Thinker = "Ollama · qwen3.5:9b", Worker = null };
        delegated = true;
        Require(window.AgentRoute(solo, false, ref delegated) is (Agent.Ollama, { Name: "qwen3.5:9b" }) && !delegated, "A single local model agent runs on its own");
        Require(window.AgentPrelude(felix).Contains("You are Felix") && window.AgentPrelude(felix).Contains("Ship small changes"), "The agent's soul and memory open every chat");
        const string fact = "Prefer small commits.";
        var memoryAgentPicker = (ComboBox)window.FindName("AgentPick");
        var composer = (TextBox)window.FindName("Prompt");
        memoryAgentPicker.SelectedItem = MainWindow.SmartRouting;
        Require(window.RunCommand("/remember " + fact) && composer.Text == "/remember " + fact
            && !window.AgentPrelude(felix).Contains(fact), "Remember preserves the draft until a saved agent is selected");
        memoryAgentPicker.SelectedItem = felix.Name;
        Require(window.RunCommand(composer.Text) && composer.Text.Length == 0
            && window.AgentPrelude(felix).Contains(fact), "Remember saves locally and the saved agent sees the fact in its next prompt");
        Require(window.RunCommand("/remember " + new string('x', 501)) && composer.Text.Length > 0
            && !window.AgentPrelude(felix).Contains(new string('x', 501)), "Remember rejects overlong facts and preserves the draft");
        composer.Clear();
        var monday = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
        var routine = new Routine("review", felix.Id, "Review", "Review my notes.", 60, true, true, monday);
        Require(!routine.Due("project-a", monday.AddHours(1)), "Legacy routines wait for the user to assign a project");
        routine = routine with { ProjectId = "project-a" };
        Require(routine.Due("project-a", monday.AddHours(1)) && !routine.Due("project-b", monday.AddHours(1))
            && !routine.Due("project-a", monday.AddMinutes(59)) && !routine.Due("project-a", monday.AddDays(5)),
            "Routines respect the bound project, interval and weekday schedule");
        var lib = window.Library;
        File.WriteAllText(Path.Combine(lib, "MAIN.md"), "Always use wrangler for Cloudflare.");
        Directory.CreateDirectory(Path.Combine(lib, "clozr"));
        File.WriteAllText(Path.Combine(lib, "clozr", "deploy.md"), "Clozr deploys from main.");
        File.WriteAllText(Path.Combine(folder, "agents", "felix01", "STYLE.md"), "Terse replies.");
        var reader = felix with { Files = [Path.Combine("clozr", "deploy.md"), Path.Combine("..", "secret.md")] };
        var knowledge = window.AgentPrelude(reader);
        Require(window.MainContext().Contains("wrangler") && window.LibraryFiles().Contains(Path.Combine("clozr", "deploy.md"))
            && knowledge.Contains("Clozr deploys from main") && knowledge.Contains("Terse replies"),
            "MAIN.md reaches every run; agents read their attached library files and extra notes in their folder");
        for (var i = 0; i < 65; i++) window.Learn($"ok\n```field-guide\n- lesson {i}\n```");
        var guide = File.ReadAllLines(Path.Combine(window.Library, "FIELD_GUIDE.md"));
        Require(guide.Length == 61 && guide[0] == "# Field guide" && guide[^1] == "- lesson 64" && window.MainContext().Contains("- lesson 64") && !window.MainContext().Contains("- lesson 4\n"),
            "Agents add lessons to a shared FIELD_GUIDE.md capped at 60 lines, and every run reads it");
        Connectors.Apply([new ConnectorState("agentmail", true, Connectors.Protect("am_test_key")), new ConnectorState("agentphone", false, Connectors.Protect("ap_x"))]);
        Require(Environment.GetEnvironmentVariable("AGENTDECK_MCP_AGENTMAIL_0") == "am_test_key" && !BrowserTool.CodexConfig.Contains("am_test_key")
            && BrowserTool.CodexConfig.Contains("agentmail = { url = \"https://mcp.agentmail.to/mcp\", env_http_headers = { \"x-api-key\" = \"AGENTDECK_MCP_AGENTMAIL_0\" }")
            && BrowserTool.ClaudeConfig.Contains("\"agentmail\":{\"type\":\"http\"") && BrowserTool.ClaudeConfig.Contains("${AGENTDECK_MCP_AGENTMAIL_0}")
            && BrowserTool.ClaudeAllowed.Contains("mcp__agentmail") && !BrowserTool.ClaudeAllowed.Contains("agentphone") && System.Text.Json.JsonDocument.Parse(BrowserTool.ClaudeConfig) is not null,
            "Turned-on connectors reach Codex and Claude as MCP servers, with keys only in environment variables");
        Connectors.Apply([]);
        delegated = false;
        Require(window.AgentRoute(felix with { Thinker = "Hermes", Worker = null }, false, ref delegated).Agent == Agent.Hermes
            && window.AgentRoute(felix with { Thinker = "Factory droid", Worker = null }, false, ref delegated).Agent == Agent.Droid
            && window.ModelChoices().Contains("Hermes") && window.ModelChoices().Contains("Factory droid"),
            "Hermes and Factory droid can be an agent's thinker or picked under the chat");
        window.SwarmPost("swarm-test", "You", "task", "Pick a name");
        window.SwarmPost("swarm-test", "Felix", "result", "Call it Deck");
        Require(window.SwarmThread("swarm-test").Count == 2 && window.SwarmContext("swarm-test", "Nova").Contains("[result] Felix: Call it Deck"),
            "Swarm chat keeps a per-project thread that the next agent reads");
        File.Delete(window.SwarmFile("swarm-test"));
        window.StartRemote();
        using (var http = new System.Net.Http.HttpClient())
        {
            var blocked = http.GetAsync($"http://127.0.0.1:{MainWindow.RemotePort}/thread").GetAwaiter().GetResult().StatusCode;
            using var asked = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, $"http://127.0.0.1:{MainWindow.RemotePort}/");
            asked.Headers.Add("Tailscale-User-Login", "you@example.com");
            var page = http.Send(asked);
            Require(blocked == System.Net.HttpStatusCode.Forbidden && page.IsSuccessStatusCode && page.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("AgentDeck"),
                "Phone access page answers only requests that come through Tailscale serve");
        }
        window.StopRemote();
        if (File.Exists(MainWindow.VoiceModel) && Environment.GetEnvironmentVariable("AGENTDECK_VOICE_WAV") is { } wav && File.Exists(wav))
        {
            var heardText = MainWindow.Transcribe(File.ReadAllBytes(wav)[44..]).GetAwaiter().GetResult();
            Require(heardText.Contains("terminal", StringComparison.OrdinalIgnoreCase), $"Push-to-talk transcribes speech on this PC ({heardText})");
        }
        var handed = Path.Combine(Path.GetTempPath(), "agentdeck-handoff.mp3");
        File.WriteAllBytes(handed, new byte[2048]);
        Require(MainWindow.HandedFiles($"Done. Saved to {handed}.\nAlso C:\\nope\\missing.wav") is [var only] && only == handed
            && window.FileCard(handed) is Border,
            "Files an agent writes out by full path become cards with Open and Show in folder");
        File.Delete(handed);
        Require(AgentActivity.Summary([new(ActivityKind.Connector, "agentmail", DateTimeOffset.Now), new(ActivityKind.Command, "dir", DateTimeOffset.Now),
            new(ActivityKind.Command, "git status", DateTimeOffset.Now)]) == "Used AgentMail, ran 2 commands",
            "The chat says which connectors and commands an agent used");
        window.Remember(felix, "Done.\n```memory\n- Trevor deploys with wrangler\n```");
        Require(File.ReadAllText(Path.Combine(folder, "agents", "felix01", "MEMORY.md")).Contains("Trevor deploys with wrangler"), "Agents save new memory lines to MEMORY.md");
        var picker = (ComboBox)window.FindName("AgentPick");
        typeof(MainWindow).GetField("settings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, new Settings(ClaudePaused: false, ClaudeCreditsOff: true, SetupComplete: true, SwitchAtPercent: 80));
        ClaudeClient.Limits["test"] = new LimitWindow("5h", 85, null);
        var over = window.Effective();
        ClaudeClient.Limits.TryRemove("test", out _);
        Require(over.ClaudePaused && !window.Effective().ClaudePaused && window.ModelChoices().Contains("Ollama · qwen3.5:9b"),
            "Claude drops out of routing once its plan usage passes the slider limit, and every installed model is pickable");
        window.GetType().GetMethod("RefreshAgents", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [null]);
        picker.SelectedItem = "Ollama · qwen3.5:9b";
        var single = window.ActiveAgent;
        delegated = true;
        Require(single is { Thinker: "Ollama · qwen3.5:9b" } && window.AgentRoute(single, false, ref delegated).Agent == Agent.Ollama,
            "Picking a model under the chat runs that model on its own");
        ((ComboBox)window.FindName("AgentPick")).SelectedItem = MainWindow.SmartRouting;
        Require(window.ActiveAgent is null && store.Load("active-agent", "") == MainWindow.SmartRouting, "Smart routing switches agents off");
        window.EditAgent(felix);
        Require(((TextBlock)window.FindName("SettingsTitle")).Text == "Edit Felix" && ((StackPanel)window.FindName("SettingsBody")).Children.OfType<Border>().Count() == 6,
            "Agent editor has profile, models, soul, memory, skills and library sections");
        window.Close();
        store.Save("agents", new List<AgentProfile>());
        store.Save("active-agent", MainWindow.SmartRouting);
    }

    private static void CheckChatAndSettings(DeckStore store, string folder)
    {
        store.Save("entries:general", new List<Entry> { new("You", "Get me a md file to fix the bug", []),
            new("Codex · Answer", "I can't verify live conditions for San Antonio right now. [See the current temperature and today's forecast from the National Weather Service.](https://forecast.weather.gov/MapClick.php?lat=29.4241&lon=-98.4936) Background: https://www.weather.gov/ewx/.",
                [new("CODEX_GEMINI_FLEX_FIX.md", "C:\\x\\CODEX_GEMINI_FLEX_FIX.md", 19_000, 0, 0)], Model: "Codex · gpt-6.1-sol"),
            new("Ollama · Delegated worker", "<think>Check the field name first.</think>Here is the fix:\n```cs\nvar tier = \"flex\";\n```", []),
            new("Codex · Answer", "Two ways to do this.\n```question\n{\"question\": \"Which deploy target?\", \"options\": [\"Cloudflare Workers\", \"Local only\", \"Skip deploy\"], \"multi\": false}\n```", []),
            new("Codex · Answer", "Working through it.\n```tasks\n[{\"text\": \"Check why AgentDeck is down\", \"status\": \"done\"}, {\"text\": \"Add admin command cards\", \"status\": \"active\"}, {\"text\": \"Smoke test, commit, relaunch\", \"status\": \"pending\"}]\n```\nRun this:\n```powershell-admin\nGet-Service W32Time | Restart-Service\n```", []) });
        var window = new MainWindow(store, folder);
        var rows = ((StackPanel)window.FindName("Conversation")).Children.Cast<FrameworkElement>().ToArray();
        var replyHeading = (DockPanel)((StackPanel)rows[1]).Children[0];
        Require(replyHeading.Children.OfType<Image>().Count() == 1 &&
            replyHeading.Children.OfType<TextBlock>().Single().Text.Contains("GPT-6.1 Sol"),
            "A stored reply restores its full model name and icon when the chat reopens");
        var reply = (StackPanel)((Border)((StackPanel)rows[1]).Children[1]).Child;
        var replyText = ((TextBox)reply.Children[0]).Text;
        Require(!replyText.Contains("https://") && replyText.Contains("National Weather Service. [1]") && replyText.Contains("weather.gov [2]")
            && ((StackPanel)Details(reply).Single(x => (string?)x.Tag == "sources").Child).Children.Count == 2, "Links become numbered citations with a Sources list");
        var worker = (StackPanel)((Border)((StackPanel)rows[2]).Children[1]).Child;
        Require(((TextBox)worker.Children[0]).Text == "Here is the fix:\n[code 1]"
            && Details(worker).Select(x => (string)x.Tag).SequenceEqual(["thinking", "code0"]) && Details(worker).All(x => x.Visibility == Visibility.Collapsed),
            "Thinking and code sit in collapsed sections under the answer");
        var asking = (StackPanel)((Border)((StackPanel)rows[3]).Children[1]).Child;
        var questionCard = asking.Children.OfType<Border>().Single(x => (string?)x.Tag == "question");
        Require(((TextBox)asking.Children[0]).Text == "Two ways to do this." && ((StackPanel)questionCard.Child).Children.OfType<Button>().Count() == 3
            && ((StackPanel)questionCard.Child).Children.OfType<CheckBox>().Any(), "Agent questions render as a card with options, own answer and fresh context");
        if (Environment.GetEnvironmentVariable("AGENTDECK_USAGE_PNG") is { Length: > 0 } questionPng)
        {
            var bubble = (FrameworkElement)((StackPanel)rows[3]).Children[1];
            bubble.Measure(new Size(620, double.PositiveInfinity));
            bubble.Arrange(new Rect(bubble.DesiredSize));
            var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)bubble.ActualWidth * 2, (int)bubble.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var dc = backdrop.RenderOpen())
                dc.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, new Rect(bubble.RenderSize));
            shot.Render(backdrop);
            shot.Render(bubble);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
            using var file = File.Create(Path.ChangeExtension(questionPng, ".question.png"));
            encoder.Save(file);
        }
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var build = typeof(MainWindow).GetMethod("BuildContext", flags)!;
        var withHistory = (string)build.Invoke(window, ["Next step", new List<Attachment>()])!;
        typeof(MainWindow).GetField("freshContext", flags)!.SetValue(window, true);
        var fresh = (string)build.Invoke(window, ["Next step", new List<Attachment>()])!;
        Require(withHistory.Contains("Two ways to do this") && !fresh.Contains("Two ways to do this") && fresh.Contains("```question"),
            "Fresh context drops chat history; every agent is told how to ask");
        var steps = (StackPanel)((Border)((StackPanel)rows[4]).Children[1]).Child;
        Require(!((TextBox)steps.Children[0]).Text.Contains("admin command") && !((TextBox)steps.Children[0]).Text.Contains("```")
            && ((StackPanel)steps.Children.OfType<Border>().Single(x => (string?)x.Tag == "tasks").Child).Children.Count == 3
            && steps.Children.OfType<Border>().Any(x => (string?)x.Tag == "admin") && fresh.Contains("```powershell-admin") && fresh.Contains("```tasks"),
            "Task checklists and admin command cards render; agents are told both formats");
        var adminDir = Path.Combine(folder, "admin-check");
        Directory.CreateDirectory(adminDir);
        File.WriteAllText(Path.Combine(adminDir, "t.ps1"), "Write-Output 'hello from admin'; exit 3");
        using (var shell = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
            AdminShell.Arguments(Path.Combine(adminDir, "t.ps1"), Path.Combine(adminDir, "t.log"))) { UseShellExecute = false, CreateNoWindow = true })!)
        {
            shell.WaitForExit(30_000);
            Require(shell.ExitCode == 3 && File.ReadAllText(Path.Combine(adminDir, "t.log")).Contains("hello from admin"), "Admin wrapper captures output and exit code");
        }
        window.ShowTool("Files", false);
        var host = (Grid)window.FindName("ToolHost");
        Require(((FrameworkElement)window.FindName("ActivityView")).Visibility == Visibility.Collapsed && host.Children.Count == 2
            && ((System.Windows.Controls.ColumnDefinition)window.FindName("MonitorColumn")).Width.Value >= 520, "Files tab opens a wider workspace panel and hides Activity");
        window.ShowTool("Terminal", false);
        // The pseudo console only attaches a child when the host has no console of its own (the desktop app). This console test host cannot show
        // command output, so it checks that a shell session starts; the typed-command path was checked in the running app.
        window.RunTerminal("Write-Output ('agent' + 'deck')");
        Require(window.TerminalText.Contains("PowerShell in"), "Terminal tab starts a pseudo-console shell session");
        // Built-in browser: leaving the tab, hiding the workspace or switching tools must never throw the browser (and its page) away.
        // A console test host cannot start WebView2 (no shown window), so this checks the control is created once and kept.
        window.ShowTool("Browser", false);
        var web = window.BrowserWeb;
        Require(web is not null, "Browser tab creates its WebView2 control on first open");
        window.ShowTool("Files", false);
        window.ToggleMonitor(window, new RoutedEventArgs());
        window.ToggleMonitor(window, new RoutedEventArgs());
        window.ShowTool("Browser", false);
        Require(ReferenceEquals(window.BrowserWeb, web) && web!.Visibility == Visibility.Visible, "Browser control is kept across tab switches and hiding the workspace");
        window.NewBrowserTab();
        var second = window.BrowserWeb;
        Require(window.BrowserTabCount == 2 && second is not null && !ReferenceEquals(web, second) &&
            web!.Visibility == Visibility.Collapsed, "New browser tabs have separate WebView2 controls");
        Require(window.SwitchBrowserTab(0) && ReferenceEquals(window.BrowserWeb, web) && second!.Visibility == Visibility.Collapsed,
            "Switching browser tabs preserves their original pages");
        window.CloseBrowserTab(0);
        Require(window.BrowserTabCount == 1 && ReferenceEquals(window.BrowserWeb, second), "Closing the active browser tab selects its neighbor");
        window.CloseBrowserTab(0);
        Require(window.BrowserTabCount == 0 && window.BrowserWeb is null, "The last browser tab can be closed");
        window.NewBrowserTab();
        Require(window.BrowserTabCount == 1 && window.BrowserWeb is not null, "A new browser tab can be opened after closing all tabs");
        // Title bar: File, Edit, View and Help sit in the right-hand cluster with Alt access keys; only the logo and name stay left.
        var heads = (StackPanel)window.FindName("MenuHeads");
        var cluster = (StackPanel)heads.Parent;
        Require(DockPanel.GetDock(cluster) == Dock.Right && cluster.Children.OfType<Button>().Select(b => b.Content as string).Take(3).SequenceEqual(["Projects", "Monitor", "Skills"])
            && heads.Children.OfType<Button>().Select(b => (string)b.Content).SequenceEqual(["_File", "_Edit", "_View", "_Help"]),
            "File, Edit, View and Help live in the right cluster next to Projects and Monitor, with Alt keys");
        // Who sent it and when: my messages carry my name and the time above them; a teammate's land on the left with their name.
        var at = new DateTimeOffset(2026, 12, 9, 8, 32, 0, TimeSpan.Zero).ToLocalTime();
        Require(MainWindow.Header(new Entry("You", "hi", [], at, Sender: "Trevor Rice")).EndsWith("Trevor Rice · Dec 9, " + at.ToString("h:mm tt")) || at.Date == DateTime.Today, "Message header reads name and time");
        var theme = (System.Windows.Media.SolidColorBrush)Application.Current.Resources["Canvas"];
        var before = theme.Color;
        Appearance.Apply(window, "Claude", null);
        Require(((System.Windows.Media.SolidColorBrush)Application.Current.Resources["Canvas"]).Color != before && ((System.Windows.Media.SolidColorBrush)Application.Current.Resources["Mint"]).Color.ToString() == "#FFD97757", "Claude theme repaints the window colors live");
        Appearance.Apply(window, "AgentDeck", null);
        Require(Appearance.Parse("#2F6FEB") is not null && Appearance.Parse("nonsense") is null && Appearance.ReadableOn(System.Windows.Media.Colors.White) == System.Windows.Media.Brushes.Black, "Bubble colors parse and pick readable text");
        // Composer chips and usage ring replace the big dropdown row; commands agents run show as collapsible rows.
        var agentChip = (Button)window.FindName("AgentChip");
        Require(((StackPanel)agentChip.Content).Children.OfType<TextBlock>().Single().Text == "Smart routing" && ((Button)window.FindName("ModeChip")).Content is StackPanel
            && ((FrameworkElement)window.FindName("LegacyControls")).Visibility == Visibility.Collapsed, "Composer shows agent and mode as compact chips instead of dropdown boxes");
        var catalog = new[] { "gpt-6.1-sol", "gpt-6.2-sol" };
        typeof(MainWindow).GetField("availableCodexModels", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(window, catalog);
        window.RefreshSidebar();
        var picker = (ComboBox)window.FindName("AgentPick");
        picker.SelectedItem = "Codex · gpt-6.2-sol";
        Require(((StackPanel)agentChip.Content).Children.OfType<TextBlock>().Single().Text == "GPT-6.2 Sol" &&
            ModelIcons.Slot("Codex · gpt-6.1-sol") != ModelIcons.Slot("Codex · gpt-6.2-sol") &&
            ModelIcons.Slot("Claude Opus") != ModelIcons.Slot("Claude Sonnet"),
            "Model picker pairs full version names with distinct Codex and Claude icons");
        window.RefreshModelSidebar("Codex · gpt-6.1-sol");
        var modelSidebar = (DockPanel)((ContentControl)window.FindName("SidebarModel")).Content;
        Require(modelSidebar.Children.OfType<Image>().Count() == 1 &&
            modelSidebar.Children.OfType<TextBlock>().Single().Text == "Running · GPT-6.1 Sol",
            "Sidebar shows the exact running model beside its icon");
        window.UpdateRing(50);
        Require(((FrameworkElement)window.FindName("UsageArc")).Visibility == Visibility.Visible && ((FrameworkElement)window.FindName("UsageRing")).ToolTip is string ring && ring.Contains("50%"), "Usage ring in the composer shows the tightest limit");
        var conversation = (StackPanel)window.FindName("Conversation");
        var rowsBefore = conversation.Children.Count;
        window.ShowActivity(new ActivityItem("c1", "git log -4 --oneline", null, null, false));
        window.ShowActivity(new ActivityItem("c1", "git log -4 --oneline", "abc123 fix", 0, true));
        var activity = (StackPanel)conversation.Children[^1];
        var title = (DockPanel)activity.Children[0];
        var output = (TextBox)((StackPanel)((Border)activity.Children[1]).Child).Children[1];
        Require(conversation.Children.Count == rowsBefore + 1 && title.Children.OfType<TextBlock>().First().Text == "Ran git log -4 --oneline" && ((Border)activity.Children[1]).Visibility == Visibility.Collapsed
            && output.Text.Contains("$ git log -4 --oneline") && output.Text.Contains("abc123 fix"), "Command activity is one collapsed row that opens to the shell output");
        // A console test host gives ConPTY no pseudo-console, so the agent run is only checked when the shell is live.
        if (window.TerminalText.Contains("PS "))
        {
            var agentRun = window.RunTerminalForAgent("Write-Output (6 * 7)", TimeSpan.FromSeconds(20));
            Require(agentRun.Wait(25_000) && agentRun.Result.Trim() == "42", "Agents run terminal commands and get only that command's output: " + (agentRun.IsCompleted ? agentRun.Result : "timeout"));
        }
        Require(BrowserTool.CodexConfig.Contains("agentdeck = { command") && BrowserTool.CodexConfig.Contains("--mcp") && BrowserTool.ClaudeConfig.Contains("\"agentdeck\"")
            && BrowserTool.ClaudeAllowed.StartsWith("mcp__agentdeck"), "Codex and Claude get AgentDeck's terminal and browser tools");
        window.ShowTool("Activity", false);
        Require(rows[0].HorizontalAlignment == HorizontalAlignment.Right && rows[1].HorizontalAlignment == HorizontalAlignment.Left, "Your messages sit right, agent replies left");
        var toolbar = (StackPanel)((StackPanel)rows[1]).Children[2];
        Require(toolbar.Children.OfType<Button>().Count() == 5 && toolbar.Opacity == 0, "Agent replies carry a hidden toolbar: copy, run again, pin, read aloud, quote");
        Require(MainWindow.Ago(DateTimeOffset.Now) == "Just now" && MainWindow.Ago(DateTimeOffset.Now.AddMinutes(-5)) == "5 min ago", "Reply timestamp reads Just now, then minutes");
        window.GetType().GetMethod("EditSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [false]);
        var panel = (FrameworkElement)window.FindName("SettingsPanel");
        Require(panel.Visibility == Visibility.Visible && ((StackPanel)window.FindName("SettingsBody")).Children.OfType<Border>().Count() == 8, "Settings opens as a panel with eight sections (agents, you and appearance, notifications, library, routing, updates, saved logins, API keys)");
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1320, 820));
        root.Arrange(new Rect(0, 0, 1320, 820));
        root.UpdateLayout();
        window.GetType().GetMethod("SetBusy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, [true]);
        ((TextBlock)window.FindName("ThinkingLabel")).Text = "Running a command";
        ((TextBlock)window.FindName("ThinkingTime")).Text = "19s";
        root.UpdateLayout();
        Require(((FrameworkElement)window.FindName("ThinkingRow")).Visibility == Visibility.Visible, "Thinking indicator shows while an agent works");
        var projectsList = (ListBox)window.FindName("ProjectsList");
        Require(!projectsList.IsEnabled && System.Windows.Media.VisualTreeHelper.GetChild(projectsList, 0) is Border { Background: SolidColorBrush { Color: var listColor } }
            && listColor == ((SolidColorBrush)Application.Current.FindResource("Panel")).Color, "Projects list keeps its dark surface while a run is busy");
        Require(panel.ActualWidth <= 380 && panel.ActualHeight > 600, "Settings panel docks to the right edge");
        if (Environment.GetEnvironmentVariable("AGENTDECK_USAGE_PNG") is { Length: > 0 } png)
        {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1320, 820, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.ChangeExtension(png, ".window.png"));
            encoder.Save(file);
        }
        using (var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters()))
            panel.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
        Require(panel.Visibility == Visibility.Collapsed, "Escape closes the settings panel");
        ((List<Attachment>)typeof(MainWindow).GetField("draft", flags)!.GetValue(window)!).Add(new("Screenshot 2026-12-06 173645.png", "C:/x/s.png", 90_000, 1027, 725));
        typeof(MainWindow).GetMethod("RefreshDraft", flags)!.Invoke(window, null);
        Require(((WrapPanel)window.FindName("DraftAttachments")).Children[0] is Grid { Children.Count: 2 }, "Remove badge sits on the attachment card");
        ((FrameworkElement)window.FindName("DropOverlay")).Visibility = Visibility.Visible;
        if (Environment.GetEnvironmentVariable("AGENTDECK_USAGE_PNG") is { Length: > 0 } dropPng)
        {
            root.Measure(new Size(1320, 820));
            root.Arrange(new Rect(0, 0, 1320, 820));
            root.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1320, 820, 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var dc = backdrop.RenderOpen())
                dc.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, new Rect(0, 0, 1320, 820));
            bitmap.Render(backdrop);
            bitmap.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.ChangeExtension(dropPng, ".drop.png"));
            encoder.Save(file);
        }
        Require(TextSafety.Answer("noise " + "Okay, the user said test... </think> Got it!") == "Got it!" && TextSafety.Answer("<think>still going") == ""
            && TextSafety.Answer("Plain answer") == "Plain answer", "Ollama reasoning is hidden, only the answer shows");
        BrowserTool.Enabled = true;
        using (var config = System.Text.Json.JsonDocument.Parse(BrowserTool.ClaudeConfig))
            Require(config.RootElement.GetProperty("mcpServers").GetProperty(BrowserTool.Server).GetProperty("args")[3].GetString() == "chrome-devtools-mcp@1.15.0", "Chrome MCP config is valid JSON for Claude Code");
        Require(BrowserTool.CodexConfig.Contains("--autoConnect"), "Codex gets the auto-connect Chrome server");
        BrowserTool.Enabled = false;
        window.Close();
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

    private static IEnumerable<Border> Details(StackPanel card) =>
        card.Children.OfType<StackPanel>().Single(x => (string?)x.Tag == "details").Children.OfType<Border>();

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}