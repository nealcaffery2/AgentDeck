using System.IO;
using AgentDeck;

/// <summary>Security sweep: approval gates, saved-login scoping, terminal environment, downloads. No network.</summary>
internal static class SweepSecurityChecks
{
    public static async Task RunAsync()
    {
        // Approval modes decide; Swarm and Build never skip the card on their own.
        Require(!Approvals.Skips(Approvals.Ask, "Swarm", true) && !Approvals.Skips(Approvals.Ask, "Build", true) && !Approvals.Skips(Approvals.AutoReview, "Swarm", true),
            "Swarm and Build modes still ask (or review) before agent actions");
        Require(Approvals.Skips(Approvals.RunEverything, "Ask", true) && Approvals.Skips(Approvals.AutoReview, "Full", true) && !Approvals.Skips(Approvals.Ask, "Full", true),
            "Only run everything, or Full mode for an agent not set to ask, skips the card");
        Require(!Approvals.Skips(Approvals.RunEverything, "Full", false), "An action that must always ask is never skipped");
        const string js = "Control pages in AgentDeck's browser?", sign = "Sign in with a saved login?";
        Require(Approvals.AlwaysKey(js, "Page: a.com\n\nscript one") == Approvals.AlwaysKey(js, "Page: a.com\n\nscript two")
            && Approvals.AlwaysKey(js, "Page: a.com\n\nx") != Approvals.AlwaysKey(js, "Page: b.com\n\nx")
            && Approvals.AlwaysKey(sign, "Page: a.com\nType the password") != Approvals.AlwaysKey(sign, "Page: evil.com\nType the password"),
            "Always allow for page scripts and sign-ins is per site, not per card title");

        // Saved logins: exact host, https only, re-checked inside the fill.
        Require(Vault.HostMatches("github.com", "github.com") && Vault.HostMatches("github.com", "www.github.com") && Vault.HostMatches("github.com", "GitHub.com."),
            "A saved login matches its own host and its www. twin");
        Require(!Vault.HostMatches("github.com", "gist.github.com") && !Vault.HostMatches("github.com", "evil.github.com") && !Vault.HostMatches("github.com", "github.com.evil.io"),
            "A saved login never fills on a subdomain or look-alike");
        Require(BrowserProxy.SelectedHost("1: https://bank.com/login [selected]") == "bank.com" && BrowserProxy.SelectedHost("1: http://bank.com/login [selected]") is null && BrowserProxy.SelectedHost("1: http://127.0.0.1:5000/ [selected]") == "127.0.0.1",
            "Chrome fills only on an https page (or plain http on this PC)");
        Require(Vault.FillScript(null, "password", "x", "bank.com").Contains("location.protocol !== 'https:'"), "The fill script itself refuses a page that is not https");
        Require(MainWindow.ReadsFields().IsMatch("document.querySelector('#pw').value") && MainWindow.ReadsFields().IsMatch("[...document.querySelectorAll('input[type=password]')]")
            && !MainWindow.ReadsFields().IsMatch("document.querySelector('button[type=submit]').click()"),
            "After a fill, scripts that read field values are refused but clicking submit is not");

        // Connector keys stay out of the terminal and are scrubbed from tool output.
        Environment.SetEnvironmentVariable("AGENTDECK_MCP_SWEEP_0", "sweep-secret-value");
        try
        {
            var block = Pty.EnvironmentBlock();
            Require(!block.Contains("sweep-secret-value") && !block.Contains("AGENTDECK_") && block.EndsWith("\0\0") && block.Contains("PATH=", StringComparison.OrdinalIgnoreCase),
                "The terminal starts with an explicit environment that has no AGENTDECK_* secrets");
        }
        finally { Environment.SetEnvironmentVariable("AGENTDECK_MCP_SWEEP_0", null); }
        try
        {
            Connectors.Apply([new ConnectorState("agentphone", true, Connectors.Protect("ap_sweep_key_123"))]);
            Require(Connectors.SecretValues().Contains("ap_sweep_key_123") && Connectors.SecretValues().Contains("Bearer ap_sweep_key_123"),
                "Connector header values (and the key inside Bearer) are scrubbed like vault secrets");
        }
        finally { Connectors.Apply([]); }

        // Claude in the person's own Chrome: no script or file tools.
        Require(!BrowserTool.ClaudeChromeTools.Any(t => t.Contains("evaluate") || t.Contains("upload") || t.Contains("file") || t.Contains("script")),
            "Claude in your own Chrome gets no evaluate_script, upload_file or other file tools");

        // Downloads: Mark of the Web, the path on its own line, honest resume text.
        var folder = Path.Combine(Path.GetTempPath(), "agentdeck-sweep-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "setup.exe");
            await File.WriteAllTextAsync(file, "MZ");
            NativeTools.MarkFromInternet(file, new Uri("https://example.com/setup.exe?token=abc"));
            var mark = File.ReadAllText(file + ":Zone.Identifier");
            Require(mark.Contains("ZoneId=3") && !mark.Contains("token"), "A downloaded file gets Mark of the Web (zone 3) without the link's query");
            NativeTools.MarkFromInternet(file, null);
            Require(File.ReadAllText(file + ":Zone.Identifier") == mark, "An existing mark is kept");
            var said = new VerifiedDownload(file, 2, new string('a', 64), null, 0.1).Describe();
            Require(said.Split('\n').Contains(file), "The download reply has the full path on its own line, so the chat shows a file card");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }

        Require(GpuRental.Open.Contains("anyone"), "Rented GPU offers say plainly that the address is open to anyone");
        var approvals = File.ReadAllText(RoutingIntentChecks.SourceFile("MainWindow.Approvals.cs"));
        Require(!approvals.Contains("allow.Focus()") && approvals.Contains("AutomationLiveSetting.Assertive") && !approvals.Contains("AccessKeyManager.Register(") && approvals.Contains("ModifierKeys.Alt"),
            "Approval cards announce themselves without stealing focus and answer to Alt+A / Alt+D");
        var workspace = File.ReadAllText(RoutingIntentChecks.SourceFile("MainWindow.Workspace.cs"));
        Require(!workspace.Contains("BrowserApproved = true") && workspace.Contains("\"webview-app\""),
            "Page scripts never unlock sign-ins, and the terminal has its own WebView2 profile with no debugging port");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
