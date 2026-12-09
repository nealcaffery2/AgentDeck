using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentDeck;

// Connectors panel: Composio, AgentMail, Obsidian, AgentPhone as MCP servers for every agent; Orgo through Composio;
// phone-harness as a CLI agents can run in the Terminal.
public partial class MainWindow
{
    private List<ConnectorState> connectors = [];

    private void LoadConnectors()
    {
        connectors = store.Load<List<ConnectorState>>("connectors", []);
        Connectors.Apply(connectors);
        if (store.Load("remote", false))
        {
            try { StartRemote(); }
            catch (System.Net.HttpListenerException ex) { Log("Phone access could not start: " + ex.Message); }
        }
    }

    internal string ConnectorHint()
    {
        var on = Connectors.Active.Select(a => Connectors.All.First(d => d.Id == a.Id).Name).ToList();
        var hint = on.Count == 0 ? "" : $"Connected services (MCP servers): {string.Join(", ", on)}. Use them when the task needs them.\n";
        if (store.Load("phone-harness", false))
            hint += "The user's Android phone is reachable with the phone-harness CLI (run it with terminal_run; start with `phone-harness doctor`). Ask before sending messages or calls from the phone.\n";
        return hint;
    }

    private void ShowConnectors(object sender, RoutedEventArgs e)
    {
        SettingsTitle.Text = "Connectors";
        var body = SettingsBody;
        body.Children.Clear();
        TextBlock Muted(string text) => new() { Text = text, Foreground = (Brush)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
        Button Link(string text, string url)
        {
            var b = new Button { Content = text, Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4) };
            b.Click += (_, _) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return b;
        }
        body.Children.Add(Muted("Every agent run gets the services you turn on. Keys stay on this PC, encrypted for your Windows account."));
        var rows = new List<(ConnectorDef Def, CheckBox On, PasswordBox Key)>();
        foreach (var def in Connectors.All)
        {
            var saved = connectors.FirstOrDefault(c => c.Id == def.Id);
            var on = new CheckBox { Content = new TextBlock { Text = def.Name, FontWeight = FontWeights.SemiBold }, IsChecked = saved?.On == true };
            var key = new PasswordBox { Margin = new Thickness(0, 4, 0, 4), MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = def.KeyLabel };
            System.Windows.Automation.AutomationProperties.SetName(key, def.KeyLabel);
            rows.Add((def, on, key));
            Section(body, def.Name, on, Muted(def.What), Muted(def.Cost),
                new TextBlock { Text = saved?.Secret is null ? def.KeyLabel : def.KeyLabel + " (saved; leave empty to keep it)", FontSize = 12 }, key, Link("Get a key", def.Signup));
        }
        var remoteOn = store.Load("remote", false);
        var remoteState = Muted(remoteOn ? "On. Open the address below on any device signed in to your tailnet." : "Off.");
        var remoteButton = new Button { Content = remoteOn ? "Turn off phone access" : "Turn on phone access", Style = (Style)FindResource("QuietButton"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 4, 8, 4) };
        remoteButton.Click += async (_, _) =>
        {
            remoteButton.IsEnabled = false;
            try
            {
                var turnOn = !store.Load("remote", false);
                if (turnOn) StartRemote(); else StopRemote();
                var address = await TailscaleServeAsync(turnOn);
                store.Save("remote", turnOn);
                remoteState.Text = turnOn ? $"On: {address} (only your tailnet can open it)" : "Off.";
                remoteButton.Content = turnOn ? "Turn off phone access" : "Turn on phone access";
                Log(turnOn ? $"Phone access on at {address}" : "Phone access off");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or System.Net.HttpListenerException or System.Text.Json.JsonException or KeyNotFoundException)
            {
                remoteState.Text = ShortError(ex);
                StopRemote();
            }
            finally { remoteButton.IsEnabled = true; }
        };
        Section(body, "Phone access (Tailscale)", Muted("Chat with your agents from your phone over Tailscale serve: private to your tailnet, never public."), remoteState, remoteButton);
        Section(body, "Orgo",Muted("Cloud computers agents can see and click. Turn on Composio, then ask an agent to use the Orgo toolkit; Composio sends you the connect link."),
            Muted("Paid after $3 credit."), Link("orgo.ai", "https://www.orgo.ai"));
        var phone = new CheckBox { Content = new TextBlock { Text = "Let agents use phone-harness", FontWeight = FontWeights.SemiBold }, IsChecked = store.Load("phone-harness", false) };
        Section(body, "Phone (phone-harness)", phone,
            Muted("Agents drive your own Android phone over adb (iPhone needs a Mac). Install it once, then run `phone-harness doctor` in the Terminal tab."),
            Muted(Connectors.OnPath(Connectors.PhoneHarness) ? "phone-harness is installed." : "phone-harness is not on PATH yet."),
            Link("Install guide", "https://github.com/phone-harness/phone-harness"));
        var error = new TextBlock { Foreground = Brushes.IndianRed, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 0, 0) };
        var save = new Button { Content = "Save connectors", Background = (Brush)FindResource("Mint"), Foreground = (Brush)FindResource("Canvas"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) };
        save.Click += async (_, _) =>
        {
            save.IsEnabled = false;
            error.Text = "";
            try
            {
                var next = new List<ConnectorState>();
                foreach (var (def, on, key) in rows)
                {
                    var saved = connectors.FirstOrDefault(c => c.Id == def.Id);
                    var typed = key.Password.Trim();
                    var state = typed.Length > 0 ? new ConnectorState(def.Id, on.IsChecked == true, Connectors.Protect(typed))
                        : saved is null ? new ConnectorState(def.Id, false, null) : saved with { On = on.IsChecked == true };
                    if (state.On && state.Secret is null) throw new InvalidOperationException($"{def.Name} needs its key.");
                    if (def.Id == "composio" && state.On && (typed.Length > 0 || state.Url is null))
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                        var (url, headers) = await Connectors.ComposioSessionAsync(Connectors.Unprotect(state.Secret!), timeout.Token);
                        state = state with { Url = url, Headers = headers.ToDictionary(h => h.Key, h => Connectors.Protect(h.Value)) };
                    }
                    next.Add(state);
                }
                connectors = next;
                store.Save("connectors", connectors);
                store.Save("phone-harness", phone.IsChecked == true);
                Connectors.Apply(connectors);
                Log($"Connectors: {(Connectors.Active.Count == 0 ? "none" : string.Join(", ", Connectors.Active.Select(a => a.Id)))}");
                CloseSettings(this, new RoutedEventArgs());
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException or OperationCanceledException or System.Security.Cryptography.CryptographicException)
            {
                error.Text = ShortError(ex);
            }
            finally { save.IsEnabled = true; }
        };
        body.Children.Add(save);
        body.Children.Add(error);
        SettingsPanel.Visibility = Visibility.Visible;
        Motion.SlideIn(SettingsPanel);
    }
}
