using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Automation;

namespace AgentDeck;

public partial class MainWindow
{
    private const string DesktopStopped = "Error: the user stopped screen control for this task (Ctrl+Alt+Backspace or Stop). Do not use desktop tools again; tell the user what you did and where you stopped.";

    /// <summary>Screen control tools (desktop_*). Off unless Settings > DesktopControl is on, and only for tasks that asked for screen control.</summary>
    private async Task<string> DesktopToolAsync(string name, JsonObject args, CancellationToken ct)
    {
        // CheckAccess already refused a desktop task with the setting off; this catches a setting turned off mid-task.
        if (!settings.DesktopControl) return "Error: " + CapabilityRouter.DesktopOff;
        if (WorkspaceSession.Current.Value is not { Active: true } session || !session.Needs.Desktop)
            return "Error: screen control is only given to tasks that ask for it, like \"take over my screen\" or \"click around in Spotify\".";
        var run = session.Desktop ??= new DesktopRun();
        if (run.Revoked) return DesktopStopped;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, run.Cancel.Token);
        if (DesktopControl.SecureDesktop()) return "Error: a Windows security screen (UAC or the lock screen) is showing. AgentDeck never touches it; ask the user to answer it.";
        try
        {
            return name switch
            {
                "desktop_screenshot" => await DesktopScreenshotAsync(session, run, args, linked.Token),
                "desktop_elements" => await DesktopElementsAsync(session, run, args, linked.Token),
                "desktop_click" => await DesktopClickAsync(session, run, args, linked.Token),
                "desktop_type" => await DesktopTypeAsync(session, run, args, linked.Token),
                "desktop_key" => await DesktopKeyAsync(session, run, args, linked.Token),
                "desktop_scroll" => await DesktopScrollAsync(session, run, args, linked.Token),
                "desktop_open_app" => await DesktopOpenAppAsync(session, run, args, linked.Token),
                _ => "Error: unknown screen control tool " + name + ".",
            };
        }
        catch (OperationCanceledException) when (run.Revoked && !ct.IsCancellationRequested) { return DesktopStopped; }
        catch (DesktopPausedException ex) { run.Paused = true; return "Error: " + ex.Message + " The next screen action asks the user first. Take a new desktop_screenshot before continuing."; }
        catch (TimeoutException) { return "Error: the app did not answer UI Automation in time. Use desktop_screenshot and click by x,y instead."; }
        catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or COMException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "Error: " + TextSafety.Clean(ex.Message);
        }
    }

    private static string? DeskText(JsonObject args, string key) => args[key] is JsonValue v && v.TryGetValue<string>(out var s) && s.Trim().Length > 0 ? s.Trim() : null;
    private static int? DeskNumber(JsonObject args, string key)
    {
        if (args[key] is not JsonValue v) return null;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<double>(out var d) && double.IsFinite(d) && Math.Abs(d) < 1e6) return (int)Math.Round(d);
        return v.TryGetValue<string>(out var s) && int.TryParse(s, out var p) ? p : null;
    }
    private static bool DeskFlag(JsonObject args, string key) => args[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>The approval step for screen control. Null means go ahead; otherwise the error the agent gets.
    /// The first action of a task always asks and names the app in front; anything that looks like buying, sending, deleting or installing
    /// asks every time, even in Run everything.</summary>
    private async Task<string?> DesktopGateAsync(WorkspaceSession session, DesktopRun run, string action, WindowInfo? window, bool everyTime, bool risky, CancellationToken ct)
    {
        if (window is not null && DesktopControl.Blocked(window) is { } off) return $"Error: AgentDeck never controls {off}. Ask the user to handle that window themselves.";
        var mode = Approvals.Of(agentProfiles.FirstOrDefault(a => a.Id == session.AgentId));
        if (mode == Approvals.ReadOnly) return "Error: this agent is read only, so it cannot control the screen. Tell the user what you would do instead.";
        var first = !run.Approved;
        if (!first && !run.Paused && !everyTime && !risky) return null;
        var front = window ?? (DesktopControl.TargetWindow(run) is var target && target != 0 ? DesktopControl.Describe(target) : null);
        var app = front?.Label ?? "no app window";
        var detail = first ? $"The agent wants to see and control your screen for this task.\nApp in front: {app}\nStop it any time with Ctrl+Alt+Backspace.\n\nFirst action: {action}"
            : run.Paused ? $"Screen control paused because the mouse moved or another window came to the front.\nResume with: {action}\nApp: {app}"
            : $"{action}\nApp: {app}";
        // A pause is the person taking the mouse back: only they resume it, whatever the run mode.
        if (risky || run.Paused)
        {
            if (!await AskInChatAsync("Allow this screen action?", detail, risky ? "This looks like it buys, pays, sends, deletes, installs or signs out, so AgentDeck always asks." : null))
                return "Error: the user declined. Do not retry the same action.";
        }
        else if (await ApproveAsync(first ? "Let the agent control your screen?" : "Allow this screen action?", detail, canSkip: !first) is { Ok: false } no)
            return no.Why;
        ct.ThrowIfCancellationRequested();
        // The task may have ended while the first card was open: starting now would leave the pill and panic key behind.
        if (!session.Active) return "Error: the task has ended.";
        if (first)
        {
            run.Approved = true;
            DesktopControl.Begin(run);
            // The pill and the panic key go away with the task, whether it finishes, fails or is stopped.
            void End() => Dispatcher.BeginInvoke(() => DesktopControl.End(run));
            session.Ended += End;
            session.Stop.Register(End);
            if (!DesktopControl.PanicKeyRegistered) Log("Ctrl+Alt+Backspace is taken by another app; Stop in AgentDeck still ends screen control.");
        }
        run.Paused = false;
        return null;
    }

    private async Task<string> DesktopScreenshotAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var monitors = DesktopControl.Monitors();
        var which = DeskText(args, "monitor") ?? (DeskNumber(args, "monitor") is { } n ? n.ToString() : "all");
        ScreenRect area;
        if (which.Equals("all", StringComparison.OrdinalIgnoreCase)) area = DesktopControl.VirtualScreen();
        else if (int.TryParse(which, out var index) && index >= 0 && index < monitors.Count) area = monitors[index].Bounds;
        else return $"Error: monitor must be all or a number from 0 to {monitors.Count - 1}.";
        if (await DesktopGateAsync(session, run, "Take a screenshot of " + (which == "all" ? "your screen" : "monitor " + which), null, false, false, ct) is { } refused) return refused;
        var shot = DesktopControl.Capture(area);
        run.Map = shot.Map;
        AgentActivity.Report(ActivityKind.Command, "Screen · screenshot");
        session.CapturedImage = shot.Path;
        AddCapturedImage(shot.Path);
        var desk = DesktopControl.VirtualScreen();
        return JsonSerializer.Serialize(new
        {
            path = shot.Path, width = shot.Width, height = shot.Height, scale = Math.Round(shot.Map.Scale, 4), origin = new { x = shot.Map.OriginX, y = shot.Map.OriginY },
            virtual_screen = new { x = desk.X, y = desk.Y, width = desk.Width, height = desk.Height },
            monitors = monitors.Select((m, i) => new { index = i, x = m.Bounds.X, y = m.Bounds.Y, width = m.Bounds.Width, height = m.Bounds.Height, primary = m.Primary }),
        }) + "\nx and y for desktop_click and desktop_scroll are pixels of this image. If you cannot see images, use desktop_elements.";
    }

    private async Task<string> DesktopElementsAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var title = DeskText(args, "window");
        var handle = title is null ? DesktopControl.TargetWindow(run) : DesktopControl.FindWindow(title);
        if (handle == 0) return title is null ? "Error: no app window is open. Use desktop_open_app first." : $"Error: no open window title contains \"{title}\".";
        var window = DesktopControl.Describe(handle);
        if (await DesktopGateAsync(session, run, "Read the buttons and fields of " + window.Label, window, false, false, ct) is { } refused) return refused;
        var found = await Task.Run(() => DesktopControl.Elements(handle, 150), ct).WaitAsync(TimeSpan.FromSeconds(8), ct);
        run.LastTarget = handle;
        var map = run.Map ?? DesktopControl.DefaultMap();
        AgentActivity.Report(ActivityKind.Command, "Screen · read " + window.Process);
        return JsonSerializer.Serialize(new
        {
            window = window.Title, app = window.Process, coordinates = "screenshot pixels (scale " + Math.Round(map.Scale, 4) + ")",
            elements = found.Select((e, i) =>
            {
                var (x, y) = map.ToShot(e.Bounds.Left, e.Bounds.Top);
                var (cx, cy) = map.ToShot(e.Bounds.Left + e.Bounds.Width / 2, e.Bounds.Top + e.Bounds.Height / 2);
                return new { i, name = e.Name, type = e.Type, x, y, width = (int)Math.Round(e.Bounds.Width * map.Scale), height = (int)Math.Round(e.Bounds.Height * map.Scale), center_x = cx, center_y = cy, enabled = e.Enabled, password = e.Password ? true : (bool?)null };
            }),
        }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    }

    private async Task<string> DesktopClickAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var button = DeskText(args, "button")?.ToLowerInvariant() ?? "left";
        if (button is not ("left" or "right" or "middle")) return "Error: button must be left, right or middle.";
        var twice = DeskFlag(args, "double");
        var verb = (twice ? "Double-click" : "Click") + (button == "left" ? "" : " (" + button + " button)");
        int sx, sy;
        WindowInfo window;
        if (DeskText(args, "element") is { } wanted)
        {
            var title = DeskText(args, "window");
            var handle = title is null ? DesktopControl.TargetWindow(run) : DesktopControl.FindWindow(title);
            if (handle == 0) return title is null ? "Error: no app window is open." : $"Error: no open window title contains \"{title}\".";
            window = DesktopControl.Describe(handle);
            if (DesktopControl.Blocked(window) is { } off) return $"Error: AgentDeck never controls {off}.";
            var element = await Task.Run(() => DesktopControl.FindElement(handle, wanted), ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
            if (element is null) return $"Error: no element named \"{wanted}\" in {window.Label}. Use desktop_elements to see the names.";
            if (!element.Enabled) return $"Error: \"{element.Name}\" is disabled right now.";
            var action = $"{verb} \"{element.Name}\" ({element.Type})";
            if (await DesktopGateAsync(session, run, action, window, true, DesktopControl.Risky(element.Name, window.Title), ct) is { } refused) return refused;
            run.LastTarget = handle;
            AgentActivity.Report(ActivityKind.Command, "Screen · " + action);
            // A plain left click on an element is pressed through UI Automation: no pointer, no z-order surprises.
            if (button == "left" && !twice && await Task.Run(() => DesktopControl.Activate(element.Source), ct).WaitAsync(TimeSpan.FromSeconds(10), ct))
            {
                await Task.Delay(300, ct);
                return $"Pressed \"{element.Name}\" in {window.Label}. Take a desktop_screenshot or desktop_elements to check the result.";
            }
            (sx, sy) = ((int)(element.Bounds.Left + element.Bounds.Width / 2), (int)(element.Bounds.Top + element.Bounds.Height / 2));
            if (!await DesktopControl.BringToFrontAsync(handle, ct)) return $"Error: could not bring {window.Label} to the front.";
            // As on the coordinate path: another window may now cover the element's center, and the click would land in it.
            if (DesktopControl.WindowAt(sx, sy) != handle) return $"Error: \"{element.Name}\" in {window.Label} is covered or has moved. Call desktop_elements again.";
        }
        else
        {
            if (DeskNumber(args, "x") is not { } x || DeskNumber(args, "y") is not { } y) return "Error: give x and y from the latest desktop_screenshot, or element with a name from desktop_elements.";
            (sx, sy) = (run.Map ?? DesktopControl.DefaultMap()).ToScreen(x, y);
            if (!DesktopControl.VirtualScreen().Contains(sx, sy)) return "Error: that point is off the screen. Use pixels from the latest desktop_screenshot.";
            var handle = DesktopControl.WindowAt(sx, sy);
            if (handle == 0) return "Error: there is no window at that point.";
            window = DesktopControl.Describe(handle);
            if (window.Pid == Environment.ProcessId) return "Error: that spot is AgentDeck's own window. Ask the user to move or minimize AgentDeck, then take a new desktop_screenshot.";
            var target = await Task.Run(() => DesktopControl.ElementAt(sx, sy), ct).WaitAsync(TimeSpan.FromSeconds(4), ct);
            var action = $"{verb} at ({x}, {y})" + (target is { Name.Length: > 0 } t ? $" on \"{t.Name}\" ({t.Type})" : "");
            if (await DesktopGateAsync(session, run, action, window, true, DesktopControl.Risky(target?.Name, window.Title), ct) is { } refused) return refused;
            run.LastTarget = handle;
            AgentActivity.Report(ActivityKind.Command, "Screen · " + action);
            // The approval click put AgentDeck in front, maybe over the spot; give the front back and make sure the same app is under the point.
            await DesktopControl.BringToFrontAsync(handle, ct);
            if (DesktopControl.WindowAt(sx, sy) != handle) return $"Error: {window.Label} is no longer at that spot. Take a new desktop_screenshot.";
        }
        await DesktopControl.ClickAsync(sx, sy, button, twice, ct);
        await Task.Delay(300, ct);
        return $"{verb} done in {window.Label}. Take a desktop_screenshot to check the result.";
    }

    /// <summary>Brings the target app back in front after an approval and checks what has focus there. Null means ready.</summary>
    private async Task<string?> DesktopFocusAsync(WindowInfo window, bool typing, CancellationToken ct)
    {
        if (!await DesktopControl.BringToFrontAsync(window.Handle, ct)) return $"Error: could not bring {window.Label} to the front. Click into it first.";
        for (var wait = 0; DesktopControl.UserHoldingKeys(); wait++)
        {
            if (wait >= 20) return "Error: a Ctrl, Alt, Shift or Windows key is held down on the keyboard. Ask the user to let go, then try again.";
            await Task.Delay(50, ct);
        }
        var focus = await Task.Run(() => DesktopControl.Focused(), ct).WaitAsync(TimeSpan.FromSeconds(4), ct);
        if (focus is { Pid: var pid } && pid == Environment.ProcessId) return "Error: AgentDeck's own window has the keyboard. AgentDeck never types into itself.";
        if (typing && focus is { Password: true }) return "Error: the focused field is a password box. AgentDeck never types passwords; ask the user to type it themselves.";
        return null;
    }

    private async Task<string> DesktopTypeAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var text = args["text"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        if (text.Length == 0) return "Error: text is empty.";
        if (text.Length > 5000) return "Error: text is over 5,000 characters; type it in parts.";
        var handle = DesktopControl.TargetWindow(run);
        if (handle == 0) return "Error: no app window is open to type into.";
        var window = DesktopControl.Describe(handle);
        // When the app is already in front its focused field can be checked before asking; after an approval it is checked again below.
        var focus = DesktopControl.Foreground() == handle ? await Task.Run(() => DesktopControl.Focused(), ct).WaitAsync(TimeSpan.FromSeconds(4), ct) : null;
        if (focus is { Password: true }) return "Error: the focused field is a password box. AgentDeck never types passwords; ask the user to type it themselves.";
        var preview = text.Length > 400 ? text[..400] + "..." : text;
        var risky = DesktopControl.Risky(focus?.Name, window.Title);
        if (await DesktopGateAsync(session, run, "Type: " + preview, window, true, risky, ct) is { } refused) return refused;
        if (await DesktopFocusAsync(window, true, ct) is { } notReady) return notReady;
        // The field was unknown while AgentDeck was in front; a field named like Send or Pay still gets its own question.
        if (!risky && await Task.Run(() => DesktopControl.Focused(), ct).WaitAsync(TimeSpan.FromSeconds(4), ct) is { Name: var field } && DesktopControl.Risky(field))
        {
            if (!await AskInChatAsync("Allow this screen action?", $"Type into \"{field}\": {preview}\nApp: {window.Label}", "This looks like it sends, pays or deletes, so AgentDeck always asks."))
                return "Error: the user declined. Do not retry the same action.";
            if (await DesktopFocusAsync(window, true, ct) is { } lost) return lost;
        }
        run.LastTarget = handle;
        AgentActivity.Report(ActivityKind.Command, "Screen · typing in " + window.Process);
        var typed = await DesktopControl.TypeAsync(text, handle, ct);
        return $"Typed {typed} characters into {window.Label}.";
    }

    private async Task<string> DesktopKeyAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var keys = DeskText(args, "keys");
        if (DesktopControl.ParseKeys(keys) is not { } codes) return "Error: keys must be one key or shortcut, like enter, esc, ctrl+s, ctrl+shift+t, alt+tab or f5.";
        var handle = DesktopControl.TargetWindow(run);
        if (handle == 0) return "Error: no app window is open.";
        var window = DesktopControl.Describe(handle);
        var focus = DesktopControl.Foreground() == handle ? await Task.Run(() => DesktopControl.Focused(), ct).WaitAsync(TimeSpan.FromSeconds(4), ct) : null;
        if (await DesktopGateAsync(session, run, "Press " + keys, window, true, DesktopControl.Risky(keys, focus?.Name, window.Title), ct) is { } refused) return refused;
        if (await DesktopFocusAsync(window, false, ct) is { } notReady) return notReady;
        run.LastTarget = handle;
        AgentActivity.Report(ActivityKind.Command, "Screen · " + keys);
        DesktopControl.Press(codes);
        await Task.Delay(200, ct);
        return $"Pressed {keys} in {window.Label}.";
    }

    private async Task<string> DesktopScrollAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        if (DeskNumber(args, "x") is not { } x || DeskNumber(args, "y") is not { } y || DeskNumber(args, "amount") is not { } amount || amount == 0) return "Error: give x, y and a non-zero amount.";
        var (sx, sy) = (run.Map ?? DesktopControl.DefaultMap()).ToScreen(x, y);
        if (!DesktopControl.VirtualScreen().Contains(sx, sy)) return "Error: that point is off the screen.";
        var handle = DesktopControl.WindowAt(sx, sy);
        if (handle == 0) return "Error: there is no window at that point.";
        var window = DesktopControl.Describe(handle);
        if (window.Pid == Environment.ProcessId) return "Error: that spot is AgentDeck's own window. Ask the user to move or minimize AgentDeck.";
        // Scrolling only moves the view, so after the first approval it does not ask again.
        if (await DesktopGateAsync(session, run, $"Scroll {(amount > 0 ? "up" : "down")} at ({x}, {y})", window, false, false, ct) is { } refused) return refused;
        await DesktopControl.BringToFrontAsync(handle, ct);
        if (DesktopControl.WindowAt(sx, sy) != handle) return $"Error: {window.Label} is no longer at that spot. Take a new desktop_screenshot.";
        run.LastTarget = handle;
        await DesktopControl.ScrollAsync(sx, sy, Math.Clamp(amount, -50, 50), ct);
        await Task.Delay(200, ct);
        return $"Scrolled {Math.Abs(Math.Clamp(amount, -50, 50))} notches {(amount > 0 ? "up" : "down")} in {window.Label}.";
    }

    private async Task<string> DesktopOpenAppAsync(WorkspaceSession session, DesktopRun run, JsonObject args, CancellationToken ct)
    {
        var name = DeskText(args, "name");
        if (name is null) return "Error: give the app's name.";
        if (await DesktopControl.ResolveAppAsync(name, ct) is not { } app) return $"Error: no installed app or program on PATH is called \"{name}\". Check the name in the Start menu.";
        if (await DesktopGateAsync(session, run, "Open " + app.Label, null, true, DesktopControl.Risky(name, app.Label), ct) is { } refused) return refused;
        AgentActivity.Report(ActivityKind.Command, "Screen · open " + name);
        System.Diagnostics.Process.Start(app.Start)?.Dispose();
        await Task.Delay(1500, ct);
        if (DesktopControl.Foreground() is var front && front != 0 && DesktopControl.Describe(front).Pid != Environment.ProcessId) run.LastTarget = front;
        return $"Opened {app.Label}. Apps can take a few seconds to appear; take a desktop_screenshot to see it.";
    }
}
