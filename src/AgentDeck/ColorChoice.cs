using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AgentDeck;

// Pick a color from a 48-color pack, or open the color picker for anything else. Text holds the hex ("" means the default).
internal sealed class ColorChoice : StackPanel
{
    private readonly Border preview = new() { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock label = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 12 };
    private readonly UniformGrid grid = new() { Columns = 8, Margin = new Thickness(0, 8, 0, 6) };
    private readonly string fallback;
    private string value;

    public string Text { get => value; set { this.value = value; Refresh(); } }

    public ColorChoice(string current, string fallbackHex, string fallbackName)
    {
        value = current; fallback = fallbackHex;
        Margin = new Thickness(0, 4, 0, 12);
        label.Foreground = (Brush)Application.Current.FindResource("Muted");
        preview.BorderBrush = (Brush)Application.Current.FindResource("Line");
        var head = new StackPanel { Orientation = Orientation.Horizontal, Children = { preview, label } };
        var reset = new Button { Content = fallbackName, Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(12, 0, 0, 0) };
        reset.Click += (_, _) => Text = "";
        var custom = new Button { Content = "Custom…", Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(4, 0, 0, 0) };
        head.Children.Add(reset); head.Children.Add(custom);
        Children.Add(head);
        foreach (var hex in Pack()) grid.Children.Add(Swatch(hex));
        Children.Add(grid);
        var popup = new Popup { PlacementTarget = custom, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
        popup.Child = Picker(c => Text = Hex(c), () => Appearance.Parse(Text) ?? Appearance.Parse(fallback)!.Value);
        custom.Click += (_, _) => popup.IsOpen = true;
        Refresh();
    }

    private void Refresh()
    {
        var color = Appearance.Parse(value) ?? Appearance.Parse(fallback)!.Value;
        preview.Background = new SolidColorBrush(color);
        label.Text = value.Length == 0 ? "Default" : value.ToUpperInvariant();
        foreach (Border b in grid.Children) b.BorderBrush = (string)b.Tag == value.ToUpperInvariant() ? Brushes.White : Brushes.Transparent;
    }

    private Border Swatch(string hex)
    {
        var b = new Border { Height = 26, Margin = new Thickness(2), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Appearance.Parse(hex)!.Value), BorderThickness = new Thickness(2), Tag = hex, Cursor = Cursors.Hand, ToolTip = hex };
        System.Windows.Automation.AutomationProperties.SetName(b, "Color " + hex);
        b.MouseLeftButtonUp += (_, _) => Text = hex;
        b.Focusable = true;
        b.KeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) { Text = hex; e.Handled = true; } };
        return b;
    }

    // 8 grays, then 5 rows of 8 hues from deep to light.
    private static IEnumerable<string> Pack()
    {
        for (var i = 0; i < 8; i++) yield return Hex(FromHsv(0, 0, 0.12 + i * 0.12));
        double[] hues = [4, 28, 50, 135, 175, 212, 262, 330];
        foreach (var (s, v) in new[] { (0.85, 0.55), (0.80, 0.75), (0.75, 0.95), (0.50, 1.0), (0.28, 1.0) })
            foreach (var h in hues) yield return Hex(FromHsv(h, s, v));
    }

    internal static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    internal static Color FromHsv(double h, double s, double v)
    {
        var c = v * s; var x = c * (1 - Math.Abs(h / 60 % 2 - 1)); var m = v - c;
        var (r, g, b) = (int)(h / 60) switch { 0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x), 3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x) };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    // Saturation and brightness square plus a hue strip: drag, nothing to type.
    private static FrameworkElement Picker(Action<Color> chosen, Func<Color> start)
    {
        double hue = 212, sat = 0.8, val = 0.9;
        var hueColor = new SolidColorBrush(FromHsv(hue, 1, 1));
        var square = new Grid { Width = 220, Height = 150, Cursor = Cursors.Cross, Background = hueColor };
        square.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Colors.Transparent, 0) });
        square.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90) });
        var dot = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        square.Children.Add(dot);
        var strip = new Border { Width = 220, Height = 16, Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
            Background = new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(i => new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6.0))), 0) };
        var knob = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        var strip2 = new Grid { Width = 220, Margin = new Thickness(0, 10, 0, 0) };
        strip.Margin = new Thickness(0); strip2.Children.Add(strip); strip2.Children.Add(knob);
        var swatch = new Border { Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 10, 0, 0) };
        void Update(bool report)
        {
            hueColor.Color = FromHsv(hue, 1, 1);
            dot.Margin = new Thickness(sat * 220 - 7, (1 - val) * 150 - 7, 0, 0);
            knob.Margin = new Thickness(hue / 360 * 204, 0, 0, 0);
            var c = FromHsv(hue, sat, val);
            swatch.Background = new SolidColorBrush(c);
            if (report) chosen(c);
        }
        void Drag(object s, MouseEventArgs e, Action<Point> apply)
        {
            var el = (UIElement)s;
            if (e.LeftButton != MouseButtonState.Pressed) return;
            apply(e.GetPosition(el)); Update(true);
        }
        square.MouseDown += (s, e) => { square.CaptureMouse(); Drag(s, e, p => { sat = Math.Clamp(p.X / 220, 0, 1); val = 1 - Math.Clamp(p.Y / 150, 0, 1); }); };
        square.MouseMove += (s, e) => Drag(s, e, p => { sat = Math.Clamp(p.X / 220, 0, 1); val = 1 - Math.Clamp(p.Y / 150, 0, 1); });
        square.MouseUp += (_, _) => square.ReleaseMouseCapture();
        strip.MouseDown += (s, e) => { strip.CaptureMouse(); Drag(s, e, p => hue = Math.Clamp(p.X / 220, 0, 1) * 359); };
        strip.MouseMove += (s, e) => Drag(s, e, p => hue = Math.Clamp(p.X / 220, 0, 1) * 359);
        strip.MouseUp += (_, _) => strip.ReleaseMouseCapture();
        var box = new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 4, 12, 12), Background = (Brush)Application.Current.FindResource("Panel"),
            BorderBrush = (Brush)Application.Current.FindResource("Line"), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.5 }, Child = new StackPanel { Children = { square, strip2, swatch } } };
        box.Loaded += (_, _) =>
        {
            var c = start();
            var max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0; var min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0;
            val = max; sat = max == 0 ? 0 : (max - min) / max;
            var d = max - min;
            hue = d == 0 ? hue : max == c.R / 255.0 ? 60 * (((c.G - c.B) / 255.0 / d + 6) % 6) : max == c.G / 255.0 ? 60 * ((c.B - c.R) / 255.0 / d + 2) : 60 * ((c.R - c.G) / 255.0 / d + 4);
            Update(false);
        };
        return box;
    }
}
