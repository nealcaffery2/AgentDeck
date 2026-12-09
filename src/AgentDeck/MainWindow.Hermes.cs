using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentDeck;

public partial class MainWindow
{
    private HermesOptions HermesSettings => store.Load("hermes-runtime", new HermesOptions());
    private string HermesProfile(string? agentId, string chatId) => Path.Combine(data, "hermes-profiles", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(agentId ?? "chat:" + chatId)))[..24]);
    private void ShowHermes(object sender, RoutedEventArgs e)
    {
        SettingsTitle.Text = "Hermes runtime"; var body = SettingsBody; body.Children.Clear(); var saved = HermesSettings;
        TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 4, 0, 8) };
        TextBox Field(string label, string value) { var field = new TextBox { Text = value, MinHeight = 34, Margin = new Thickness(0, 4, 0, 10) }; System.Windows.Automation.AutomationProperties.SetName(field, label); return field; }
        var enabled = new CheckBox { Content = "Enable Hermes", IsChecked = saved.On, Margin = new Thickness(0, 6, 0, 8) };
        var auto = new CheckBox { Content = new TextBlock { Text = "Use Hermes for eligible local Auto-agent tasks", TextWrapping = TextWrapping.Wrap }, IsChecked = saved.Auto, Margin = new Thickness(0, 6, 0, 8) };
        var source = Field("Hermes source folder", saved.Source); var python = Field("Hermes Python interpreter", saved.Python);
        var model = Field("Hermes model", saved.Model); var endpoint = Field("Hermes model endpoint", saved.BaseUrl);
        var secret = new PasswordBox { MinHeight = 34, Margin = new Thickness(0, 4, 0, 10) }; System.Windows.Automation.AutomationProperties.SetName(secret, "Hermes model API key");
        var status = Note("Hermes owns a separate profile for each saved agent or standalone chat. Workspace actions use AgentDeck's scoped tools and visible panels. Email and phone use the same native connections as other models.");
        body.Children.Add(status);
        var install = new Button { Content = "Install managed Hermes runtime", Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
        var cancel = new Button { Content = "Cancel installation", Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left }; CancellationTokenSource? pending = null;
        cancel.Click += (_, _) => pending?.Cancel();
        install.Click += async (_, _) =>
        {
            if (pending is not null) return; install.IsEnabled = false; cancel.Visibility = Visibility.Visible;
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(20)); pending = deadline;
            try
            {
                var destination = Path.Combine(data, "runtimes", "hermes"); Directory.CreateDirectory(destination);
                status.Text = "Installing pinned upstream Hermes and its locked Python dependencies. Git, uv and internet access are required. Existing agent profiles are preserved.";
                using var cli = new ProviderProcess("powershell", destination, ["-NoProfile", "-File", Path.Combine(AppContext.BaseDirectory, "Hermes", "install.ps1"), "-Destination", destination]);
                await cli.ReadAllAsync(deadline.Token); if (await cli.ExitAsync(deadline.Token) != 0) throw await cli.FailureAsync("Hermes installation", deadline.Token);
                source.Text = Path.Combine(destination, "source"); python.Text = Path.Combine(destination, "python", "Scripts", "python.exe");
                status.Text = "Installed. Choose a model, save and check the runtime.";
            }
            catch (Exception ex) { status.Text = ShortError(ex); }
            finally { pending = null; install.IsEnabled = true; cancel.Visibility = Visibility.Collapsed; }
        };
        var choose = new Button { Content = "Use existing Hermes checkout…", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        choose.Click += (_, _) => { var dialog = new OpenFolderDialog { Title = "Choose the Hermes source folder containing run_agent.py" }; if (dialog.ShowDialog(this) == true) { source.Text = dialog.FolderName; var candidate = Path.Combine(dialog.FolderName, ".venv", "Scripts", "python.exe"); if (File.Exists(candidate)) python.Text = candidate; } };
        var browsePython = new Button { Content = "Choose Python interpreter…", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
        browsePython.Click += (_, _) => { var dialog = new OpenFileDialog { Title = "Choose Hermes' prepared Python interpreter", Filter = "Python executable|python.exe" }; if (dialog.ShowDialog(this) == true) python.Text = dialog.FileName; };
        var local = new ComboBox { Style = (Style)FindResource("DeckComboBox"), ItemsSource = roster.Models.Where(m => m.Source == "local" && m.Completion).Select(m => m.Name).ToArray(), Margin = new Thickness(0, 4, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(local, "Use installed Ollama model for Hermes"); local.SelectionChanged += (_, _) => { if (local.SelectedItem is string name) { model.Text = name; endpoint.Text = "http://127.0.0.1:11434/v1"; } };
        Section(body, "Installation", install, cancel, choose, Note("Source folder"), source, Note("Prepared Python interpreter"), python, browsePython);
        Section(body, "Model and routing", enabled, auto, Note("Choose an installed local model"), local, Note("Model name"), model, Note("OpenAI-compatible model endpoint"), endpoint, Note("Model API key (optional for Ollama; leave blank to keep saved key)"), secret);
        body.Children.Add(Note("This Hermes version requires at least 64K context. AgentDeck prepares a separate 64K Ollama alias using your existing weights, preserves the original model, and checks the live served context. This needs more RAM/VRAM than a normal short chat."));
        var save = new Button { Content = "Save and check runtime", HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)FindResource("Mint"), Foreground = (Brush)FindResource("Canvas") };
        save.Click += async (_, _) =>
        {
            save.IsEnabled = false;
            try
            {
                var options = new HermesOptions(enabled.IsChecked == true, source.Text.Trim(), python.Text.Trim(), model.Text.Trim(), endpoint.Text.Trim().TrimEnd('/'), secret.Password.Length > 0 ? Connectors.Protect(secret.Password) : saved.Secret, auto.IsChecked == true);
                if (options.On)
                {
                    HermesClient.Validate(options);
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    using var cli = new ProviderProcess(options.Python, options.Source, ["-c", "import run_agent; import mcp; import tools.mcp.manager; print('AGENTDECK_HERMES_READY')"], new Dictionary<string, string> { ["PYTHONUTF8"] = "1", ["HERMES_HOME"] = HermesProfile(null, "health") });
                    var result = await cli.ReadAllAsync(deadline.Token);
                    if (await cli.ExitAsync(deadline.Token) != 0 || !result.Contains("AGENTDECK_HERMES_READY")) throw await cli.FailureAsync("Hermes runtime check", deadline.Token);
                }
                store.Save("hermes-runtime", options); saved = options; secret.Clear(); status.Text = options.On ? "Runtime imports passed and settings saved. Choose Hermes as an agent's thinker, or use Auto with a compatible local model. This check does not prove a model response or tool execution." : "Hermes disabled. Profiles were preserved.";
            }
            catch (Exception ex) { status.Text = ShortError(ex); }
            finally { save.IsEnabled = true; }
        };
        var test = new Button { Content = "Run read-only model and tool check", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        test.Click += async (_, _) =>
        {
            if (preparing || activeRun is not null || project is null) { status.Text = "Finish the active task and choose a chat before running the check."; return; }
            preparing = true; test.IsEnabled = save.IsEnabled = ProjectsList.IsEnabled = false;
            var previous = workspaceSession; var previousScope = WorkspaceSession.Current.Value;
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); WorkspaceSession? scope = null;
            try
            {
                var options = HermesSettings; HermesClient.Validate(options);
                scope = new WorkspaceSession { ToolPipe = taskToolPipe, Root = project.Root, ProjectId = project.Id, Hermes = options, HermesHome = HermesProfile(null, "runtime-check"),
                    Needs = TaskNeeds.Analyze("List routines", null, false), RestrictTools = ["routine_list"], Stop = deadline.Token,
                    Invoke = (name, args, ct) => Dispatcher.InvokeAsync(() => WorkspaceTool(name, args, scope!, ct)).Task.Unwrap() };
                workspaceSession = scope; WorkspaceSession.Current.Value = scope;
                status.Text = "Checking the saved model and real read-only AgentDeck tool path…";
                await HermesClient.RunAsync("Use the provided routine_list tool once. Report how many routines the tool returned, then stop. Do not create or modify anything.", _ => { }, deadline.Token);
                if (scope.SuccessfulCalls == 0) throw new InvalidOperationException("The model did not execute the required read-only tool.");
                status.Text = "Live model response and authenticated AgentDeck tool execution passed. No routines were modified.";
            }
            catch (Exception ex) { status.Text = ShortError(ex); }
            finally { scope?.Dispose(); workspaceSession = previous; WorkspaceSession.Current.Value = previousScope; preparing = false; test.IsEnabled = save.IsEnabled = ProjectsList.IsEnabled = true; }
        };
        body.Children.Add(save); body.Children.Add(test); SettingsPanel.Visibility = Visibility.Visible; Motion.SlideIn(SettingsPanel);
    }
}
