using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

/// <summary>Screen control for one task: whether the user let it start, where it last acted, and the latest screenshot's scale.</summary>
internal sealed class DesktopRun
{
    public bool Approved { get; set; }
    public bool Paused { get; set; }
    public bool Revoked { get; set; }
    public nint LastTarget { get; set; }
    public ShotMap? Map { get; set; }
    public CancellationTokenSource Cancel { get; } = new();
}

internal readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public bool Contains(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

/// <summary>Screenshot pixels to physical screen pixels: screen = origin + shot / scale.</summary>
internal readonly record struct ShotMap(int OriginX, int OriginY, double Scale)
{
    public const int MaxWidth = 1600;
    public (int X, int Y) ToScreen(double x, double y) => (OriginX + (int)Math.Round(x / Scale), OriginY + (int)Math.Round(y / Scale));
    public (int X, int Y) ToShot(double x, double y) => ((int)Math.Round((x - OriginX) * Scale), (int)Math.Round((y - OriginY) * Scale));
    public static double ScaleFor(int width) => width <= MaxWidth ? 1 : MaxWidth / (double)width;
}

internal sealed class DesktopPausedException(string message) : Exception(message);

internal sealed record DesktopElement(string Name, string Type, Rect Bounds, bool Enabled, bool Password, AutomationElement Source);

internal sealed record WindowInfo(nint Handle, int Pid, string Process, string Title, string Class)
{
    public string Label => Title.Length > 0 ? $"{Title} ({Process})" : Process;
}

/// <summary>Win32 and UI Automation for the desktop_* tools. Input goes through SendInput so it looks like a real keyboard and mouse.</summary>
internal static class DesktopControl
{
    public static readonly string[] Tools = ["desktop_screenshot", "desktop_elements", "desktop_click", "desktop_type", "desktop_key", "desktop_scroll", "desktop_open_app"];

    // ---- pure rules (smoke-tested) ----

    private static readonly Regex RiskyWords = new(@"\b(buy|purchase|pay|payment|checkout|check out|place (your )?order|send|delete|remove|uninstall|install|format|sign out|log out|transfer)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>True when any element name, window title or key names an action that spends, sends, deletes or installs: those always ask, even in Run everything.</summary>
    public static bool Risky(params string?[] texts) => texts.Any(t => !string.IsNullOrEmpty(t) && RiskyWords.IsMatch(t));

    private static readonly string[] SecureProcesses = ["consent", "credentialuibroker", "logonui", "lockapp", "sechealthui", "securityhealthhost", "securityhealthsystray"];
    private static readonly string[] SecureClasses = ["Credential Dialog Xaml Host", "$$$Secure UAP Dummy Window Class For Interim Dialog"];

    /// <summary>Why this window is off limits, or null. UAC, sign-in prompts, Windows Security and AgentDeck itself are never driven.</summary>
    public static string? Blocked(string process, string title, string className, bool own) =>
        own ? "AgentDeck's own window"
        : SecureProcesses.Contains(process.ToLowerInvariant()) || SecureClasses.Contains(className)
            || Regex.IsMatch(title, @"^\s*(User Account Control|Windows Security)\s*$", RegexOptions.IgnoreCase) ? "a Windows security prompt (UAC, sign-in or Windows Security)"
        : null;

    /// <summary>Absolute SendInput coordinates over the whole virtual desktop. Aims at the pixel's center so either rounding Windows applies lands on it,
    /// and works for monitors left of or above the primary (negative origin).</summary>
    public static (int X, int Y) Normalize(int x, int y, ScreenRect desk) => (Axis(x - desk.X, desk.Width), Axis(y - desk.Y, desk.Height));
    private static int Axis(int offset, int size) => size <= 1 ? 0 : (int)Math.Clamp((2L * Math.Clamp(offset, 0, size - 1) + 1) * 65536 / (2L * size), 0, 65535);

    private const ushort Ctrl = 0x11, Alt = 0x12, Shift = 0x10, Win = 0x5B;
    private static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = Ctrl, ["control"] = Ctrl, ["alt"] = Alt, ["shift"] = Shift, ["win"] = Win, ["windows"] = Win, ["meta"] = Win, ["cmd"] = Win,
        ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E,
        ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pgup"] = 0x21, ["pagedown"] = 0x22, ["pgdn"] = 0x22,
        ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27, ["space"] = 0x20, ["menu"] = 0x5D, ["apps"] = 0x5D, ["printscreen"] = 0x2C,
        ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["mute"] = 0xAD, ["playpause"] = 0xB3, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1, ["stop"] = 0xB2,
        [";"] = 0xBA, ["="] = 0xBB, ["plus"] = 0xBB, [","] = 0xBC, ["-"] = 0xBD, ["minus"] = 0xBD, ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0,
        ["["] = 0xDB, ["\\"] = 0xDC, ["]"] = 0xDD, ["'"] = 0xDE,
    };
    // Without the extended flag, arrows and Home/End arrive as number-pad keys when Num Lock is on.
    private static readonly HashSet<ushort> Extended = [0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, Win, 0x5D];

    /// <summary>"ctrl+shift+t" as virtual keys, modifiers first and the one main key last; null when it is not a single shortcut.</summary>
    public static ushort[]? ParseKeys(string? keys)
    {
        if (string.IsNullOrWhiteSpace(keys)) return null;
        var parts = keys.Trim().Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length is 0 or > 4 || parts.Any(p => p.Length == 0)) return null;
        var mods = new List<ushort>(); ushort? main = null;
        foreach (var part in parts)
        {
            ushort vk;
            if (Named.TryGetValue(part, out var named)) vk = named;
            else if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) vk = char.ToUpperInvariant(part[0]);
            else if (part.Length is 2 or 3 && part[0] is 'f' or 'F' && int.TryParse(part[1..], out var f) && f is >= 1 and <= 24) vk = (ushort)(0x70 + f - 1);
            else return null;
            if (vk is Ctrl or Alt or Shift or Win && parts.Length > 1) { if (mods.Contains(vk)) return null; mods.Add(vk); }
            else if (main is null) main = vk;
            else return null;
        }
        return main is { } key ? [.. mods, key] : null;
    }

    // ---- input ----

    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MouseInput Mi; [FieldOffset(0)] public KeyboardInput Ki; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int Dx, Dy; public uint Data, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort Vk, Scan; public uint Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public uint Flags; }

    /// <summary>INPUT must be 40 bytes on x64 or SendInput rejects every call; checked by the smoke test.</summary>
    internal static int InputSize => Marshal.SizeOf<Input>();
    internal static int MonitorInfoSize => Marshal.SizeOf<MonitorInfo>();

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    private const uint KeyUp = 0x2, KeyUnicode = 0x4, KeyExtended = 0x1;
    private const uint MouseMove = 0x1, MouseAbsolute = 0x8000, MouseVirtualDesk = 0x4000, MouseWheel = 0x0800;

    private static Input Key(ushort vk, bool up) => new() { Type = 1, U = new InputUnion { Ki = new KeyboardInput { Vk = vk, Flags = (up ? KeyUp : 0) | (Extended.Contains(vk) ? KeyExtended : 0) } } };
    private static Input Unicode(char c, bool up) => new() { Type = 1, U = new InputUnion { Ki = new KeyboardInput { Scan = c, Flags = KeyUnicode | (up ? KeyUp : 0) } } };
    private static Input Mouse(uint flags, int dx = 0, int dy = 0, uint data = 0) => new() { Type = 0, U = new InputUnion { Mi = new MouseInput { Dx = dx, Dy = dy, Data = data, Flags = flags } } };
    private static bool Send(Input[] batch) => SendInput((uint)batch.Length, batch, InputSize) == batch.Length;

    /// <summary>Lets go of every modifier and mouse button, after a batch Windows only partly delivered.</summary>
    public static void ReleaseAll() =>
        SendInput(11, [Key(Ctrl, true), Key(Alt, true), Key(Shift, true), Key(Win, true), Key(0x5C, true), Key(0xA2, true), Key(0xA3, true), Key(0xA4, true), Key(0xA5, true),
            Mouse(0x4 | 0x10 | 0x40), Key(0xA0, true)], InputSize);

    public static ScreenRect VirtualScreen() => new(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));

    /// <summary>Screenshot coordinates before any screenshot: the whole virtual screen, scaled as a screenshot of it would be.</summary>
    public static ShotMap DefaultMap() { var desk = VirtualScreen(); return new(desk.X, desk.Y, ShotMap.ScaleFor(desk.Width)); }

    public static (int X, int Y) Cursor() => GetCursorPos(out var p) ? (p.X, p.Y) : (int.MinValue, int.MinValue);

    /// <summary>A modifier the person is holding turns typed text into shortcuts.</summary>
    public static bool UserHoldingKeys() => new[] { Ctrl, Alt, Shift, Win, (ushort)0x5C }.Any(vk => (GetAsyncKeyState(vk) & 0x8000) != 0);

    /// <summary>Moves the pointer and confirms it arrived; anywhere else means the person moved the real mouse, which pauses control.</summary>
    public static async Task MoveAsync(int x, int y, CancellationToken ct)
    {
        var (nx, ny) = Normalize(x, y, VirtualScreen());
        if (!Send([Mouse(MouseMove | MouseAbsolute | MouseVirtualDesk, nx, ny)])) throw new InvalidOperationException("Windows blocked the mouse move.");
        await Task.Delay(40, ct);
        var (cx, cy) = Cursor();
        if (Math.Abs(cx - x) > 2 || Math.Abs(cy - y) > 2) throw new DesktopPausedException("The mouse moved while the agent was acting, so AgentDeck paused.");
    }

    public static async Task ClickAsync(int x, int y, string button, bool twice, CancellationToken ct)
    {
        var done = false;
        try
        {
            await MoveAsync(x, y, ct);
            ct.ThrowIfCancellationRequested();
            var (down, up) = button switch { "right" => (0x8u, 0x10u), "middle" => (0x20u, 0x40u), _ => (0x2u, 0x4u) };
            // Press and release travel in one batch so nothing can leave the button held between them.
            Input[] batch = twice ? [Mouse(down), Mouse(up), Mouse(down), Mouse(up)] : [Mouse(down), Mouse(up)];
            if (!Send(batch)) throw new InvalidOperationException("Windows blocked the click. The app may be running as administrator, which AgentDeck cannot control.");
            done = true;
        }
        finally { if (!done) ReleaseAll(); }
    }

    public static async Task ScrollAsync(int x, int y, int notches, CancellationToken ct)
    {
        await MoveAsync(x, y, ct);
        ct.ThrowIfCancellationRequested();
        if (!Send([Mouse(MouseWheel, data: unchecked((uint)(notches * 120)))])) throw new InvalidOperationException("Windows blocked the scroll.");
    }

    public static void Press(ushort[] keys)
    {
        var batch = keys.Select(k => Key(k, false)).Concat(Enumerable.Reverse(keys).Select(k => Key(k, true))).ToArray();
        var done = false;
        try
        {
            if (!Send(batch)) throw new InvalidOperationException("Windows blocked the key press. The app may be running as administrator, which AgentDeck cannot control.");
            done = true;
        }
        finally { if (!done) ReleaseAll(); }
    }

    /// <summary>Types as Unicode key events in short bursts, stopping when the mouse moves or another app comes to the front. Returns characters typed.</summary>
    public static async Task<int> TypeAsync(string text, nint target, CancellationToken ct)
    {
        var start = Cursor();
        var typed = 0; var done = false;
        try
        {
            foreach (var chunk in text.Replace("\r\n", "\n").Chunk(24))
            {
                ct.ThrowIfCancellationRequested();
                if (Cursor() != start) throw new DesktopPausedException($"The mouse moved while typing, so AgentDeck paused after {typed} characters.");
                if (Root(GetForegroundWindow()) != target) throw new DesktopPausedException($"Another window came to the front, so AgentDeck stopped typing after {typed} characters.");
                var batch = new List<Input>();
                foreach (var c in chunk)
                    if (c == '\n') { batch.Add(Key(0x0D, false)); batch.Add(Key(0x0D, true)); }
                    else if (c == '\t') { batch.Add(Key(0x09, false)); batch.Add(Key(0x09, true)); }
                    else if (c >= ' ') { batch.Add(Unicode(c, false)); batch.Add(Unicode(c, true)); }
                if (batch.Count > 0 && !Send([.. batch])) throw new InvalidOperationException($"Windows blocked typing after {typed} characters. The app may be running as administrator.");
                typed += chunk.Length;
                await Task.Delay(15, ct);
            }
            done = true;
            return typed;
        }
        finally { if (!done) ReleaseAll(); }
    }

    // ---- windows ----

    private delegate bool EnumWindowsProc(nint window, nint data);
    private delegate bool MonitorEnumProc(nint monitor, nint dc, ref Rect32 bounds, nint data);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint data);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorEnumProc callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool GetUserObjectInformation(nint handle, int index, StringBuilder? info, int length, out int needed);

    public static nint Root(nint window) => window == 0 ? 0 : GetAncestor(window, 2) is var root && root != 0 ? root : window;
    public static nint Foreground() => Root(GetForegroundWindow());
    public static nint WindowAt(int x, int y) => Root(WindowFromPoint(new Point { X = x, Y = y }));

    public static WindowInfo Describe(nint window)
    {
        GetWindowThreadProcessId(window, out var pid);
        var title = new StringBuilder(512); GetWindowText(window, title, title.Capacity);
        var cls = new StringBuilder(256); GetClassName(window, cls, cls.Capacity);
        string process;
        try { using var p = Process.GetProcessById(pid); process = p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { process = "unknown app"; }
        return new(window, pid, process, title.ToString(), cls.ToString());
    }

    public static string? Blocked(WindowInfo window) => Blocked(window.Process, window.Title, window.Class, window.Pid == Environment.ProcessId);

    /// <summary>UAC and the lock screen run on the secure desktop, where nothing may be sent; OpenInputDesktop fails or names it Winlogon.</summary>
    public static bool SecureDesktop()
    {
        var desktop = OpenInputDesktop(0, false, 0x0001);
        if (desktop == 0) return true;
        try
        {
            var name = new StringBuilder(64);
            return !GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out _) || !name.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(desktop); }
    }

    /// <summary>Real app windows, front to back: visible, titled, not a tool palette, not a cloaked Store frame, not AgentDeck.</summary>
    public static List<nint> TopWindows()
    {
        var found = new List<nint>();
        EnumWindows((w, _) =>
        {
            if (!IsWindowVisible(w) || IsIconic(w) || (GetWindowLong(w, -20) & 0x80) != 0) return true;
            if (DwmGetWindowAttribute(w, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            GetWindowThreadProcessId(w, out var pid);
            var title = new StringBuilder(4); GetWindowText(w, title, title.Capacity);
            if (pid != Environment.ProcessId && title.Length > 0) found.Add(w);
            return true;
        }, 0);
        return found;
    }

    public static nint FindWindow(string titlePart) =>
        TopWindows().FirstOrDefault(w => Describe(w).Title.Contains(titlePart.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The app the agent means: the one in front, unless that is AgentDeck (the person was just approving), then the last one it used, then the next real window.</summary>
    public static nint TargetWindow(DesktopRun run)
    {
        var front = Foreground();
        if (front != 0 && Describe(front).Pid != Environment.ProcessId) return front;
        if (run.LastTarget != 0 && IsWindow(run.LastTarget) && IsWindowVisible(run.LastTarget) && !IsIconic(run.LastTarget)) return run.LastTarget;
        return TopWindows().FirstOrDefault();
    }

    /// <summary>After an approval click AgentDeck is in front; hand the front back to the app before typing or clicking.</summary>
    public static async Task<bool> BringToFrontAsync(nint window, CancellationToken ct)
    {
        if (Foreground() == window) return true;
        SetForegroundWindow(window);
        await Task.Delay(150, ct);
        return Foreground() == window;
    }

    public static List<(ScreenRect Bounds, bool Primary)> Monitors()
    {
        var list = new List<(ScreenRect, bool)>();
        EnumDisplayMonitors(0, 0, (nint monitor, nint dc, ref Rect32 r, nint data) =>
        {
            var info = new MonitorInfo { Size = MonitorInfoSize };
            var primary = GetMonitorInfo(monitor, ref info) && (info.Flags & 1) != 0;
            list.Add((new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), primary));
            return true;
        }, 0);
        return list;
    }

    // ---- screenshot ----

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint source, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    public static string ShotFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "desktop-shots");

    /// <summary>Captures one screen area to a PNG no wider than ShotMap.MaxWidth. Screenshots of the person's screen are private, so older ones are deleted.</summary>
    public static (string Path, int Width, int Height, ShotMap Map) Capture(ScreenRect area)
    {
        Directory.CreateDirectory(ShotFolder);
        foreach (var old in Directory.EnumerateFiles(ShotFolder, "*.png"))
            try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height);
        try
        {
            if (screen == 0 || memory == 0 || bitmap == 0) throw new InvalidOperationException("Windows could not start a screen capture.");
            var previous = SelectObject(memory, bitmap);
            // CAPTUREBLT includes layered windows; windows marked WDA_EXCLUDEFROMCAPTURE (the control pill) stay out.
            var copied = BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020 | 0x40000000);
            SelectObject(memory, previous);
            if (!copied) throw new InvalidOperationException("Windows refused the screen capture.");
            BitmapSource image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var scale = ShotMap.ScaleFor(area.Width);
            if (scale < 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            var path = Path.Combine(ShotFolder, DateTime.Now.ToString("yyyyMMdd-HHmmss-") + Guid.NewGuid().ToString("N")[..8] + ".png");
            using (var file = File.Create(path)) encoder.Save(file);
            return (path, image.PixelWidth, image.PixelHeight, new ShotMap(area.X, area.Y, image.PixelWidth / (double)area.Width));
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            if (screen != 0) ReleaseDC(0, screen);
        }
    }

    // ---- UI Automation (call off the UI thread: a slow app must not freeze AgentDeck) ----

    private static readonly HashSet<ControlType> Useful = [ControlType.Button, ControlType.Edit, ControlType.ComboBox, ControlType.CheckBox, ControlType.RadioButton, ControlType.ListItem,
        ControlType.MenuItem, ControlType.Hyperlink, ControlType.TabItem, ControlType.TreeItem, ControlType.Slider, ControlType.Document];

    public static List<DesktopElement> Elements(nint window, int max)
    {
        var found = new List<DesktopElement>();
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<AutomationElement>();
        queue.Enqueue(AutomationElement.FromHandle(window));
        var clock = Stopwatch.StartNew();
        var visited = 0;
        // Breadth first, so the toolbar and main buttons come before the depths of a long list.
        while (queue.Count > 0 && found.Count < max && visited < 3000 && clock.ElapsedMilliseconds < 5000)
        {
            var element = queue.Dequeue(); visited++;
            try
            {
                var info = element.Current;
                if (visited > 1 && !info.IsOffscreen && !info.BoundingRectangle.IsEmpty && info.BoundingRectangle.Width > 0
                    && (info.Name.Trim().Length > 0 || Useful.Contains(info.ControlType)))
                    found.Add(new(Clip(info.Name.Trim(), 80), info.ControlType.ProgrammaticName.Replace("ControlType.", ""),
                        info.BoundingRectangle, info.IsEnabled, info.IsPassword, element));
                for (var child = walker.GetFirstChild(element); child is not null; child = walker.GetNextSibling(child)) queue.Enqueue(child);
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { }
        }
        return found;
    }

    private static string Clip(string text, int max) => text.Length > max ? text[..max] : text;

    /// <summary>The element whose name matches best: exact, then starts with, then contains; enabled ones first.</summary>
    public static DesktopElement? FindElement(nint window, string name)
    {
        var all = Elements(window, 1000).Where(e => e.Name.Length > 0).ToList();
        var wanted = name.Trim();
        return all.Where(e => e.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Concat(all.Where(e => e.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)))
            .Concat(all.Where(e => e.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))).OrderByDescending(e => e.Enabled).FirstOrDefault();
    }

    public static (string Name, string Type, bool Password, int Pid)? ElementAt(int x, int y)
    {
        try { var e = AutomationElement.FromPoint(new System.Windows.Point(x, y)).Current; return (e.Name, e.ControlType.ProgrammaticName.Replace("ControlType.", ""), e.IsPassword, e.ProcessId); }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { return null; }
    }

    public static (string Name, bool Password, int Pid)? Focused()
    {
        try { var e = AutomationElement.FocusedElement?.Current; return e is { } f ? (f.Name, f.IsPassword, f.ProcessId) : null; }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { return null; }
    }

    /// <summary>Presses the element the way its app expects (Invoke, Toggle or Select) without moving the mouse; false when it has none of those.</summary>
    public static bool Activate(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke)) { ((InvokePattern)invoke).Invoke(); return true; }
        if (element.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) { ((TogglePattern)toggle).Toggle(); return true; }
        if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) { ((SelectionItemPattern)select).Select(); return true; }
        return false;
    }

    // ---- open an app ----

    private static (DateTime At, List<(string Name, string Id)> Apps)? startApps;

    /// <summary>Start menu apps (desktop and Store) from Get-StartApps, a fixed command; the agent's text is only ever compared, never run.</summary>
    private static async Task<List<(string Name, string Id)>> StartAppsAsync(CancellationToken ct)
    {
        if (startApps is { } cached && cached.At > DateTime.UtcNow.AddMinutes(-10)) return cached.Apps;
        var list = new List<(string, string)>();
        var info = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-Command", "[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-StartApps | Select-Object Name,AppID | ConvertTo-Json -Compress" }) info.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(info) ?? throw new InvalidOperationException("PowerShell did not start.");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await process.StandardOutput.ReadToEndAsync(limit.Token);
            using var doc = JsonDocument.Parse(json.Trim().Length == 0 ? "[]" : json);
            var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToArray() : [doc.RootElement];
            foreach (var item in items)
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("Name", out var n) && item.TryGetProperty("AppID", out var id) && n.GetString() is { Length: > 0 } name && id.GetString() is { Length: > 0 and < 400 } appId && !appId.Contains('"'))
                    list.Add((name, appId));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or JsonException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { }
        startApps = (DateTime.UtcNow, list);
        return list;
    }

    /// <summary>Finds what desktop_open_app would launch: a Start menu entry, else an .exe from App Paths or PATH. Null when nothing matches.</summary>
    public static async Task<(string Label, ProcessStartInfo Start)?> ResolveAppAsync(string name, CancellationToken ct)
    {
        name = name.Trim();
        if (!ValidAppName(name)) throw new InvalidOperationException("Give only the app's name, like Spotify or notepad.exe, with no folder, quotes or arguments.");
        var apps = await StartAppsAsync(ct);
        var bare = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        var pick = apps.Where(a => a.Name.Equals(bare, StringComparison.OrdinalIgnoreCase)).Concat(apps.Where(a => a.Name.StartsWith(bare, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Name.Length))
            .Concat(apps.Where(a => a.Name.Contains(bare, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Name.Length)).FirstOrDefault();
        if (pick.Id is not null)
        {
            var explorer = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
            explorer.ArgumentList.Add(@"shell:AppsFolder\" + pick.Id);
            return (pick.Name + " (Start menu)", explorer);
        }
        if (FindExe(bare + ".exe") is { } exe) return (exe, new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) ?? "" });
        return null;
    }

    /// <summary>A name, not a command line: letters, digits, spaces and a few marks; any extension other than .exe is refused (no scripts).</summary>
    public static bool ValidAppName(string name) =>
        Regex.IsMatch(name, @"^[\p{L}\p{N}][\p{L}\p{N} ._+\-()&']{0,79}$")
        && !Regex.IsMatch(name, @"\.(bat|cmd|ps1|psm1|vbs|vbe|js|jse|wsf|wsh|msi|msp|com|scr|lnk|url|hta|reg|cpl|pif|application|appref-ms)\s*$", RegexOptions.IgnoreCase);

    private static string? FindExe(string exe)
    {
        foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
            if (hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exe)?.GetValue(null) is string registered
                && Environment.ExpandEnvironmentVariables(registered.Trim('"')) is var path && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                return path;
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try { var path = Path.Combine(Environment.ExpandEnvironmentVariables(folder), exe); if (File.Exists(path)) return path; }
            catch (ArgumentException) { }
        }
        return null;
    }

    // ---- visibility and the panic key ----

    private static readonly HashSet<DesktopRun> active = [];
    private static Window? pill;
    private static HwndSource? keySink;
    private static bool panicKey;

    /// <summary>Raised on the UI thread when the person presses Ctrl+Alt+Backspace; every active run is already cancelled.</summary>
    public static event Action? Panicked;
    public static bool PanicKeyRegistered => panicKey;

    /// <summary>Starts showing control for a run: the pill and the panic key, on the UI thread.</summary>
    public static void Begin(DesktopRun run)
    {
        if (!active.Add(run) || active.Count > 1) return;
        if (keySink is null)
        {
            // A hidden window of its own (no WS_VISIBLE): the hotkey works whichever app is in front, apart from the dictation hotkey's hook.
            keySink = new HwndSource(new HwndSourceParameters("AgentDeck screen control") { WindowStyle = 0, Width = 0, Height = 0 });
            keySink.AddHook((nint hwnd, int msg, nint w, nint l, ref bool handled) =>
            {
                if (msg == 0x0312 && w == GlobalKeys.PanicId) { handled = true; Panic(); }
                return 0;
            });
        }
        panicKey = GlobalKeys.RegisterPanic(keySink.Handle);
        ShowPill();
    }

    public static void End(DesktopRun run)
    {
        if (!active.Remove(run) || active.Count > 0) return;
        if (keySink is not null && panicKey) GlobalKeys.UnregisterPanic(keySink.Handle);
        panicKey = false;
        pill?.Close(); pill = null;
    }

    public static void Panic()
    {
        foreach (var run in active.ToArray())
        {
            run.Revoked = true;
            try { run.Cancel.Cancel(); } catch (ObjectDisposedException) { }
            End(run);
        }
        ReleaseAll();
        Panicked?.Invoke();
    }

    private static void ShowPill()
    {
        if (pill is not null) return;
        var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x00)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        dot.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
        var words = panicKey ? "AgentDeck is controlling your screen. Ctrl+Alt+Backspace to stop" : "AgentDeck is controlling your screen. Press Stop in AgentDeck to end it";
        pill = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, Focusable = false, IsHitTestVisible = false,
            Content = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(10), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.5 },
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, new TextBlock { Text = words, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 } } } },
        };
        pill.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(pill).Handle;
            // No activation, no taskbar button, and clicks fall through: an agent clicking under the pill must reach the app it sees in the screenshot.
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000000 | 0x80 | 0x20);
            // WDA_EXCLUDEFROMCAPTURE (Windows 10 2004+): the agent's screenshots never show the pill. Older Windows just shows it.
            SetWindowDisplayAffinity(handle, 0x11);
        };
        pill.Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            pill.Left = area.Left + (area.Width - pill.ActualWidth) / 2;
            pill.Top = area.Top + 8;
        };
        pill.Show();
    }
}
