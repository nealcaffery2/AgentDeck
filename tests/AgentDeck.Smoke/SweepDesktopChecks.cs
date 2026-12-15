using System.Text.Json.Nodes;
using AgentDeck;

/// <summary>Screen control rules that run without a desktop: struct sizes, coordinates, shortcuts, the risky and blocked lists, gating and routing.</summary>
internal static class SweepDesktopChecks
{
    public static Task RunAsync()
    {
        Require(DesktopControl.InputSize == 40 && DesktopControl.MonitorInfoSize == 40, "SendInput INPUT is 40 bytes and MONITORINFO 40 on x64");

        // A monitor left of the primary gives the virtual desktop a negative origin; every pixel must come back exact through Windows' 0..65535 scale.
        var desk = new ScreenRect(-1920, -200, 1920 + 2560, 1440 + 200);
        foreach (var x in new[] { -1920, -1919, -1, 0, 1, 2559, 2560 - 1 })
            foreach (var y in new[] { -200, 0, 1239 })
            {
                var (nx, ny) = DesktopControl.Normalize(x, y, desk);
                Require(nx is >= 0 and <= 65535 && ny is >= 0 and <= 65535 && desk.X + (int)((long)nx * desk.Width / 65536) == x && desk.Y + (int)((long)ny * desk.Height / 65536) == y,
                    $"Absolute coordinates land on pixel ({x}, {y}) across a negative-origin desktop");
            }
        Require(DesktopControl.Normalize(-5000, 99999, desk) == (DesktopControl.Normalize(-1920, 0, desk).X, DesktopControl.Normalize(0, 1439, desk).Y), "Points off the desktop clamp to its edge");

        var map = new ShotMap(-1920, -200, ShotMap.ScaleFor(4480));
        Require(ShotMap.ScaleFor(1600) == 1 && Math.Abs(map.Scale - 1600 / 4480d) < 1e-9, "Screenshots wider than 1600 px are scaled down, narrower ones are not");
        foreach (var (sx, sy) in new[] { (-1920, -200), (-1, 0), (2559, 1239), (700, 800) })
        {
            var (px, py) = map.ToShot(sx, sy);
            var (bx, by) = map.ToScreen(px, py);
            Require(Math.Abs(bx - sx) <= 2 && Math.Abs(by - sy) <= 2 && px is >= 0 and <= 1600, $"Screenshot pixel maps back to screen ({sx}, {sy}) within one scaled pixel");
        }

        Require(DesktopControl.ParseKeys("ctrl+s") is [0x11, 0x53] && DesktopControl.ParseKeys("Ctrl + Shift + T") is [0x11, 0x10, 0x54] && DesktopControl.ParseKeys("enter") is [0x0D]
            && DesktopControl.ParseKeys("f5") is [0x74] && DesktopControl.ParseKeys("alt+f4") is [0x12, 0x73] && DesktopControl.ParseKeys("win") is [0x5B] && DesktopControl.ParseKeys("playpause") is [0xB3],
            "Shortcuts parse to modifiers first and one main key");
        Require(new[] { "", "ctrl+ctrl+s", "ctrl+a+b", "rm -rf /", "ctrl+", "f25", "hello" }.All(k => DesktopControl.ParseKeys(k) is null), "Anything but one shortcut is refused");

        Require(new[] { "Buy now", "Place order", "Proceed to checkout", "Pay", "Send", "Delete", "Remove from library", "Uninstall", "Install", "Format disk", "Sign out", "Transfer money" }.All(t => DesktopControl.Risky(t)),
            "Buying, sending, deleting, installing and signing out always ask");
        Require(!DesktopControl.Risky("Play", "Next track", "PayPal", "Spotify Installer", null, "") && DesktopControl.Risky("Play", null, "Checkout - Google Chrome"), "Ordinary buttons do not, and a risky window title is enough");

        Require(DesktopControl.Blocked("consent", "", "", false) is not null && DesktopControl.Blocked("explorer", "User Account Control", "", false) is not null
            && DesktopControl.Blocked("SecHealthUI", "Windows Security", "ApplicationFrameWindow", false) is not null && DesktopControl.Blocked("x", "", "Credential Dialog Xaml Host", false) is not null
            && DesktopControl.Blocked("Spotify", "Spotify Premium", "Chrome_WidgetWin_1", true) is not null && DesktopControl.Blocked("Spotify", "Spotify Premium", "Chrome_WidgetWin_1", false) is null,
            "UAC, sign-in prompts, Windows Security and AgentDeck itself are off limits; ordinary apps are not");

        Require(DesktopControl.ValidAppName("Spotify") && DesktopControl.ValidAppName("notepad.exe") && DesktopControl.ValidAppName("Paint.NET")
            && !new[] { @"C:\Windows\notepad.exe", "cmd /c del", "run.bat", "x.ps1", "\"evil\"", "a;b", "" }.Any(DesktopControl.ValidAppName),
            "desktop_open_app takes an app name, never a path, script or command line");

        var desktop = TaskNeeds.Analyze("take over my screen and play my liked songs in Spotify", null, false);
        var spotify = TaskNeeds.Analyze("click around in Spotify and start my playlist", null, false);
        Require(desktop is { Desktop: true, Tools: true } && spotify.Desktop && spotify.Tier >= Tier.Standard && !TaskNeeds.Analyze("what is Spotify", null, false).Desktop, "Screen requests are recognised and need tools");
        var names = WorkspaceSession.Names(desktop, null);
        Require(DesktopControl.Tools.All(names.Contains) && !WorkspaceSession.Names(TaskNeeds.Analyze("open example.com", null, false), null).Any(n => n.StartsWith("desktop_")),
            "Only screen tasks get the desktop tools");
        Require(DeckTools.Definitions(DesktopControl.Tools).Count == DesktopControl.Tools.Length && !DeckTools.Definitions().ToJsonString().Contains('\u2014'), "Every desktop tool is defined and no tool text has an em dash");

        string? off = null;
        try { CapabilityRouter.CheckAccess(desktop, new WorkspaceAccess(Browser: true, Files: true, Terminal: true)); } catch (InvalidOperationException ex) { off = ex.Message; }
        Require(off == CapabilityRouter.DesktopOff && off.Contains("Settings") && !off.Contains('\u2014'), "With screen control off, the task explains how to turn it on");
        CapabilityRouter.CheckAccess(desktop, new WorkspaceAccess(Browser: true, Files: true, Terminal: true, Desktop: true));

        string[] chat = ["completion", "tools"];
        var text = new LocalModel("text:14b", chat, Parameters: 14, ContextTokens: 40000);
        var eyes = new LocalModel("eyes:9b", [.. chat, "vision"], Parameters: 9, ContextTokens: 40000);
        var tiny = new LocalModel("tiny:3b", [.. chat, "vision"], Parameters: 3, ContextTokens: 40000);
        var local = new Settings(SetupComplete: true, CodexPaused: true, ClaudePaused: true) with { Mode = "Local-first" };
        var access = new WorkspaceAccess(Browser: true, Files: true, Terminal: true, Desktop: true);
        Require(CapabilityRouter.Select(local, new Roster(false, false, [text, eyes, tiny]), desktop, access, [], DateTimeOffset.Now).Model == eyes, "Screen control prefers a model that can see screenshots, and not a tiny one");
        Require(CapabilityRouter.Select(local, new Roster(false, false, [text]), desktop, access, [], DateTimeOffset.Now).Model == text, "A text-only model can still take it with desktop_elements");

        // Strict provider modes win over the long-PDF and uncensored routes.
        var open = new LocalModel("huihui_ai/qwen3-abliterated:8b", chat, Parameters: 8, ContextTokens: 40000);
        var both = new Roster(true, true, [open]);
        var smart = new Settings(SetupComplete: true, CodexPaused: false, ClaudePaused: false, ClaudeCreditsOff: true);
        var pdf = TaskNeeds.Analyze("summarize this", null, false) with { Pdf = true };
        var explicitAsk = TaskNeeds.Analyze("write a poem", null, false) with { Explicit = true };
        string? claudePdf = null, gptExplicit = null;
        try { CapabilityRouter.Select(smart with { Mode = "Claude only" }, both, pdf, new WorkspaceAccess(), [], DateTimeOffset.Now); } catch (InvalidOperationException ex) { claudePdf = ex.Message; }
        try { CapabilityRouter.Select(smart with { Mode = "GPT only" }, both, explicitAsk, new WorkspaceAccess(), [], DateTimeOffset.Now); } catch (InvalidOperationException ex) { gptExplicit = ex.Message; }
        Require(claudePdf?.Contains("Claude only") == true && gptExplicit?.Contains("GPT only") == true, "Claude only never hands a PDF to Codex, GPT only never hands work to a local model");
        Require(CapabilityRouter.Select(smart with { Mode = "GPT only" }, both, pdf, new WorkspaceAccess(), [], DateTimeOffset.Now).Agent == Agent.Codex
            && CapabilityRouter.Select(smart, both, explicitAsk, new WorkspaceAccess(), [], DateTimeOffset.Now).Model == open, "Without a strict mode the PDF and uncensored routes are unchanged");

        var ended = 0;
        var session = new WorkspaceSession { Needs = desktop, Invoke = (_, _, _) => Task.FromResult("") };
        session.Ended += () => ended++;
        session.Dispose(); session.Dispose();
        Require(ended == 1 && !session.Active, "A task's end is announced once, so the control pill and panic key go with it");
        return Task.CompletedTask;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
