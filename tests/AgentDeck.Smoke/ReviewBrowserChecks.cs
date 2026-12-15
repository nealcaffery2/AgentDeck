using System.IO;
using System.Text.Json.Nodes;
using AgentDeck;

/// <summary>Browser, vault and file-safety fixes from the PR #2 review. No network, no window.</summary>
internal static class ReviewBrowserChecks
{
    public static async Task RunAsync()
    {
        static JsonNode? Args(string json) => JsonNode.Parse(json);
        Require(BrowserProxy.NavigationRefusal("navigate_page", Args("{\"url\":\"file:///C:/Users/me/.ssh/id_rsa\"}")) is not null
            && BrowserProxy.NavigationRefusal("new_page", Args("{\"url\":\"chrome://settings\"}")) is not null
            && BrowserProxy.NavigationRefusal("navigate_page", Args("{\"url\":\"https://example.com\",\"initScript\":\"alert(1)\"}")) is not null,
            "Chrome navigation through the proxy refuses file://, browser-internal pages and init scripts");
        Require(BrowserProxy.NavigationRefusal("navigate_page", Args("{\"url\":\"https://example.com\"}")) is null
            && BrowserProxy.NavigationRefusal("new_page", Args("{\"url\":\"about:blank\"}")) is null
            && BrowserProxy.NavigationRefusal("navigate_page", Args("{\"type\":\"back\"}")) is null
            && BrowserProxy.NavigationRefusal("click", Args("{\"uid\":\"1\"}")) is null,
            "http, https, back/forward and other tools pass through");
        Require(!BrowserTool.ClaudeChromeTools.Any(t => t.Contains("network")), "Network inspection tools are not allowed in the user's Chrome");
        Require(!BrowserTool.ChromeToolsFor(false).Contains("navigate_page") && !BrowserTool.ChromeToolsFor(false).Contains("new_page")
            && BrowserTool.ChromeToolsFor(true).Contains("navigate_page"), "URL tools are allowed only when the proxy can check the scheme");

        Require(new[] { "a.jar", "b.reg", "c.cpl", "d.msix", "e.appref-ms", "f.settingcontent-ms", "g.xll" }.All(MainWindow.Runnable) && !MainWindow.Runnable("notes.txt"),
            "Installers, registry files and other shell-run types ask before opening");

        Require(MainWindow.ReadsFields().IsMatch("el['value']") && MainWindow.ReadsFields().IsMatch("input.defaultValue")
            && MainWindow.ReadsFields().IsMatch("new FormData(document.forms[0])") && MainWindow.ReadsFields().IsMatch("document.querySelectorAll('input')")
            && MainWindow.ReadsFields().IsMatch("form.innerHTML") && !MainWindow.ReadsFields().IsMatch("document.querySelector('button[type=submit]').click()"),
            "The field-read guard catches bracket and default value reads but not a submit click");

        Environment.SetEnvironmentVariable("AGENTMAIL_API_KEY", "review-mail-key");
        try { Require(!Pty.EnvironmentBlock().Contains("review-mail-key"), "Connector keys Hermes blanks stay out of the terminal too"); }
        finally { Environment.SetEnvironmentVariable("AGENTMAIL_API_KEY", null); }

        var host = "review-" + Guid.NewGuid().ToString("N") + ".example";
        Require(!MainWindow.VaultTypedRecently(host), "A host nothing was typed into allows screenshots");
        MainWindow.MarkVaultTyped(host);
        Require(MainWindow.VaultTypedRecently(host) && MainWindow.VaultTypedRecently(host.ToUpperInvariant()), "A host a saved login was just typed into refuses remote screenshots");

        var root = Path.Combine(Path.GetTempPath(), "AgentDeck-review", Guid.NewGuid().ToString("N"));
        try
        {
            var shots = Directory.CreateDirectory(Path.Combine(root, "browser-shots")).FullName;
            var old = Path.Combine(shots, "old.png");
            File.WriteAllText(old, "x"); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
            Require(App.PruneOldFiles(root, DateTime.UtcNow.AddDays(-30)) == 1 && !File.Exists(old), "With no saved chats, a month-old screenshot is pruned");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        await Task.CompletedTask;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
