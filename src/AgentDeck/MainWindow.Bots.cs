using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AgentDeck;

// Bots: Hermes's own Bot Mode (named bots, their memory, chats and routines), served by an always-on Hermes on this PC.
// It has its own web profile and is not a Browser tab: agents drive those, and could otherwise message a bot or press its approval buttons as the person.
public partial class MainWindow
{
    // shortcut: one fixed address on this PC, make it a setting when the bots run on another machine
    internal static readonly Uri BotsUrl = new("http://localhost:9120/");
    private WebView2? botsWeb;
    private TextBlock? botsNotice;
    private Task? botsStart;

    internal static bool IsBotsPage(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme == BotsUrl.Scheme && uri.Host == BotsUrl.Host && uri.Port == BotsUrl.Port;

    private FrameworkElement BotsView()
    {
        botsWeb = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(20, 23, 25), Visibility = Visibility.Collapsed };
        System.Windows.Automation.AutomationProperties.SetName(botsWeb, "Hermes bots");
        botsNotice = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center };
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var reload = BrowserButton("\uE72C", "Reload bots", OpenBots);
        DockPanel.SetDock(reload, Dock.Right);
        bar.Children.Add(reload);
        bar.Children.Add(new TextBlock { Text = "Bots run in Hermes with their own memory, tools and approvals.", Foreground = (Brush)FindResource("Muted"), FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        DockPanel.SetDock(bar, Dock.Top);
        botsWeb.Loaded += (_, _) => { if (botsStart is null) OpenBots(); };
        Closed += (_, _) => botsWeb.Dispose();
        return new DockPanel { Children = { bar, new Grid { Children = { botsNotice, botsWeb } } } };
    }

    private async void OpenBots()
    {
        ShowBotsNotice("Opening your bots…");
        try
        {
            await (botsStart ??= StartBotsAsync());
            botsWeb!.CoreWebView2.Navigate(BotsUrl.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or WebView2RuntimeNotFoundException or IOException or ObjectDisposedException)
        {
            botsStart = null; // Reload tries again
            ShowBotsNotice("Could not start the Bots view. " + ShortError(ex));
        }
    }

    private async Task StartBotsAsync()
    {
        await botsWeb!.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, Path.Combine(data, "webview-bots")));
        var core = botsWeb.CoreWebView2;
        core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
        core.NavigationStarting += (_, e) => { if (!IsBotsPage(e.Uri)) { e.Cancel = true; OpenExternal(e.Uri); } };
        core.NavigationCompleted += (_, e) =>
        {
            if (e.IsSuccess) { botsNotice!.Visibility = Visibility.Collapsed; botsWeb.Visibility = Visibility.Visible; }
            else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                ShowBotsNotice($"Hermes is not answering at {BotsUrl.Authority}. Start Docker Desktop, wait a minute, then press Reload. If it is running, its sign-in password may not be set yet.");
        };
    }

    private void ShowBotsNotice(string text)
    {
        botsNotice!.Text = text;
        botsNotice.Visibility = Visibility.Visible;
        botsWeb!.Visibility = Visibility.Collapsed;
    }
}
