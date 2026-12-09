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
        var on = Connectors.Active.Select(a => Connectors.NameOf(a.Id)).ToList();
        var hint = on.Count == 0 ? "" : $"Connected services (MCP servers): {string.Join(", ", on)}. Use them when the task needs them.\n";
        if (store.Load("phone-harness", false))
            hint += "The user's Android phone is reachable with the phone-harness CLI (run it with terminal_run; start with `phone-harness doctor`). Ask before sending messages or calls from the phone.\n";
        return hint;
    }

    private async Task SignInConnector(string id, string url, Button button, TextBlock status, CheckBox? on)
    {
        button.IsEnabled = false;
        status.Text = "Finish signing in in your browser…";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var who = await Connectors.SignInAsync(id, url, data, timeout.Token);
            var saved = connectors.FirstOrDefault(c => c.Id == id);
            connectors = connectors.Where(c => c.Id != id).Append((saved ?? new ConnectorState(id, true, null)) with { On = true, SignedIn = true }).ToList();
            store.Save("connectors", connectors);
            Connectors.Apply(connectors);
            if (on is not null) on.IsChecked = true;
            status.Text = $"Signed in for {who}. No key stored.";
            RefreshOverview();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            status.Text = ShortError(ex);
        }
        finally { button.IsEnabled = true; }
    }

    // Search Composio's 1,000+ apps and open the connect page for one (needs the Composio API key).
    private FrameworkElement ComposioSearch()
    {
        var panel = new StackPanel();
        var query = new TextBox { MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(query, "Search Composio apps");
        var results = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var go = new Button { Content = "Search", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        async Task Search()
        {
            results.Children.Clear();
            var key = connectors.FirstOrDefault(c => c.Id == "composio")?.Secret;
            if (key is null)
            {
                results.Children.Add(new TextBlock { Text = "Searching the catalog needs the Composio API key. Signed in with MCP? Just ask any agent, for example \"connect my Gmail\", and it sends you the link.",
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Brush)FindResource("Muted") });
                return;
            }
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                foreach (var (slug, name, description) in await Connectors.ComposioSearchAsync(Connectors.Unprotect(key), query.Text.Trim(), timeout.Token))
                {
                    var connect = new Button { Content = "Connect", Padding = new Thickness(12, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center };
                    System.Windows.Automation.AutomationProperties.SetName(connect, "Connect " + name);
                    connect.Click += async (_, _) =>
                    {
                        try
                        {
                            using var t = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                            Process.Start(new ProcessStartInfo(await Connectors.ComposioLinkAsync(Connectors.Unprotect(key), slug, t.Token)) { UseShellExecute = true });
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException or OperationCanceledException) { connect.Content = ShortError(ex); }
                    };
                    var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                    DockPanel.SetDock(connect, Dock.Right);
                    row.Children.Add(connect);
                    var words = new StackPanel();
                    var logo = Brand.Badge(name, 30); logo.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(logo, Dock.Left); row.Children.Add(logo);
                    words.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
                    words.Children.Add(new TextBlock { Text = description, FontSize = 12, Foreground = (Brush)FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                    row.Children.Add(words);
                    results.Children.Add(row);
                }
                if (results.Children.Count == 0) results.Children.Add(new TextBlock { Text = "No apps found.", Foreground = (Brush)FindResource("Muted") });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                results.Children.Add(new TextBlock { Text = ShortError(ex), Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap });
            }
        }
        go.Click += async (_, _) => await Search();
        query.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await Search(); };
        panel.Children.Add(query);
        panel.Children.Add(go);
        panel.Children.Add(results);
        var section = new StackPanel();
        Section(section, "Composio apps", new TextBlock { Text = "Find an app (Gmail, Slack, HubSpot, Orgo, ...) and connect it.", FontSize = 12, TextWrapping = TextWrapping.Wrap }, panel);
        return section;
    }

    // Any other MCP server by URL: no key (sign in with MCP or open servers) or a header key.
    private FrameworkElement CustomServers()
    {
        var section = new StackPanel();
        var list = new StackPanel();
        foreach (var server in connectors.Where(c => c.Name is not null))
        {
            var remove = new Button { Content = "Remove", Style = (Style)FindResource("QuietButton"), Padding = new Thickness(8, 4, 8, 4) };
            var id = server.Id;
            remove.Click += (_, _) =>
            {
                connectors = connectors.Where(c => c.Id != id).ToList();
                store.Save("connectors", connectors);
                Connectors.Apply(connectors);
                ShowConnectors(this, new RoutedEventArgs());
            };
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock { Text = $"{server.Name}  ·  {server.Url}", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(row);
        }
        TextBox Field(string name) { var t = new TextBox { MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 6) }; System.Windows.Automation.AutomationProperties.SetName(t, name); return t; }
        var name = Field("Server name");
        var url = Field("Server URL");
        var header = Field("Header name (optional)");
        var key = new PasswordBox { MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(key, "Header value (optional)");
        var status = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted") };
        var add = new Button { Content = "Add server", Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        add.Click += async (_, _) =>
        {
            var label = name.Text.Trim();
            var id = new string(label.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (id.Length == 0 || !Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            {
                status.Text = "Give it a name and an http(s) MCP URL.";
                return;
            }
            var headers = header.Text.Trim().Length > 0 && key.Password.Length > 0 ? new Dictionary<string, string> { [header.Text.Trim()] = Connectors.Protect(key.Password) } : null;
            connectors = connectors.Where(c => c.Id != id).Append(new ConnectorState(id, true, null, uri.ToString(), headers, false, label)).ToList();
            store.Save("connectors", connectors);
            Connectors.Apply(connectors);
            if (headers is null) await SignInConnector(id, uri.ToString(), add, status, null); // OAuth servers ask in the browser; open servers just work
            else status.Text = "Added.";
        };
        Section(section, "Custom MCP servers", list, new TextBlock { Text = "Name", FontSize = 12 }, name, new TextBlock { Text = "MCP URL", FontSize = 12 }, url,
            new TextBlock { Text = "Key header and value, only if the server wants a key", FontSize = 12 }, header, key, add, status);
        return section;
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
        body.Children.Add(Muted("Every agent run gets the services you turn on. Sign in with MCP (no key; Codex and Claude keep the login) or paste an API key. Keys stay on this PC, encrypted for your Windows account."));
        var rows = new List<(ConnectorDef Def, CheckBox On, PasswordBox Key)>();
        foreach (var def in Connectors.All)
        {
            var saved = connectors.FirstOrDefault(c => c.Id == def.Id);
            var on = new CheckBox { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Brand.Badge(def.Name, 22), new TextBlock { Text = def.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center } } }, IsChecked = saved?.On == true };
            var key = new PasswordBox { Margin = new Thickness(0, 4, 0, 4), MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = def.KeyLabel };
            System.Windows.Automation.AutomationProperties.SetName(key, def.KeyLabel);
            rows.Add((def, on, key));
            var items = new List<UIElement> { on, Muted(def.What), Muted(def.Cost) };
            if (def.SignIn is { } signInUrl)
            {
                var status = Muted(saved?.SignedIn == true ? "Signed in with MCP." : "");
                var signIn = new Button { Content = saved?.SignedIn == true ? "Sign in again" : "Sign in with MCP (no key)", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 2, 0, 4) };
                signIn.Click += async (_, _) => await SignInConnector(def.Id, signInUrl, signIn, status, on);
                items.Add(signIn);
                items.Add(status);
            }
            items.Add(new TextBlock { Text = (def.SignIn is null ? "" : "Or paste an API key: ") + (saved?.Secret is null ? def.KeyLabel : def.KeyLabel + " (saved; leave empty to keep it)"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
            items.Add(key);
            items.Add(Link("Get a key", def.Signup));
            Section(body, def.Name, items.ToArray());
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
        body.Children.Add(ComposioSearch());
        body.Children.Add(CustomServers());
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
                    if (state.On && state.Secret is null && !state.SignedIn) throw new InvalidOperationException($"{def.Name}: sign in with MCP or paste its key.");
                    if (def.Id == "composio" && state.On && !state.SignedIn && (typed.Length > 0 || state.Url is null))
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                        var (url, headers) = await Connectors.ComposioSessionAsync(Connectors.Unprotect(state.Secret!), timeout.Token);
                        state = state with { Url = url, Headers = headers.ToDictionary(h => h.Key, h => Connectors.Protect(h.Value)) };
                    }
                    next.Add(state);
                }
                connectors = next.Concat(connectors.Where(c => c.Name is not null)).ToList();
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
