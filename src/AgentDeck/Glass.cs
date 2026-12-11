using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AgentDeck;

// Windows 11 acrylic behind the window plus translucent, rim-lit surfaces on top: the frosted-glass look.
// Windows 10 and older ignore the backdrop and simply show the dark tint.
internal static class Glass
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins m);
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int L, R, T, B; }

    public static void Attach(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var source = HwndSource.FromHwnd(handle);
        if (source?.CompositionTarget is { } target) target.BackgroundColor = Colors.Transparent;
        var dark = 1; DwmSetWindowAttribute(handle, 20, ref dark, 4);          // dark title/frame
        var round = 2; DwmSetWindowAttribute(handle, 33, ref round, 4);        // rounded corners
        var margins = new Margins { L = -1, R = -1, T = -1, B = -1 };
        DwmExtendFrameIntoClientArea(handle, ref margins);
        var acrylic = 3; DwmSetWindowAttribute(handle, 38, ref acrylic, 4);    // system backdrop: acrylic
    }

    /// <summary>The theme colors as see-through brushes, plus the light rim that makes an edge look like glass.</summary>
    public static void Brushes(Color canvas, Color panel, Color control)
    {
        Color Alpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
        var r = Application.Current.Resources;
        r["GlassCanvas"] = new SolidColorBrush(Alpha(canvas, 0xB4));
        r["GlassPanel"] = new SolidColorBrush(Alpha(panel, 0x9C));
        r["GlassCard"] = new SolidColorBrush(Alpha(control, 0x8C));
        r["GlassRim"] = new LinearGradientBrush(
            new GradientStopCollection { new(Color.FromArgb(0x55, 255, 255, 255), 0), new(Color.FromArgb(0x14, 255, 255, 255), 0.5), new(Color.FromArgb(0x30, 255, 255, 255), 1) },
            new Point(0, 0), new Point(1, 1));
    }
}
