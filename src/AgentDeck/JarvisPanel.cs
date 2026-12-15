using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgentDeck;

// Jarvis's HUD: a rotating reactor ring whose core swells with your voice and his, the state, what he heard and what he's saying.
// Always on top, never steals focus. Click the core to talk, drag to move, Esc or the x to close.
internal sealed class JarvisPanel : Window
{
    private static readonly Color Cyan = Color.FromRgb(0x5C, 0xE1, 0xFF);
    private readonly ScaleTransform pulse = new(1, 1);
    private readonly TextBlock state = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Cyan), Margin = new Thickness(0, 14, 0, 0) };
    private readonly TextBlock heard = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB4, 0xBC)), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock said = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), MaxHeight = 140, TextTrimming = TextTrimming.WordEllipsis };
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(6) };
    internal string Current { get; private set; } = "";

    public JarvisPanel(Action talk, Action closed)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        ResizeMode = ResizeMode.NoResize; Width = 340; SizeToContent = SizeToContent.Height; Title = "Jarvis";
        hide.Tick += (_, _) => { hide.Stop(); Close(); };
        Closed += (_, _) => { hide.Stop(); closed(); };

        var reactor = Reactor();
        reactor.Cursor = Cursors.Hand;
        reactor.ToolTip = "Talk to Jarvis";
        reactor.MouseLeftButtonUp += (_, e) => { e.Handled = true; talk(); };
        var close = new Button { Content = new Path { Data = Geometry.Parse("M0,0 L9,9 M9,0 L0,9"), Stroke = new SolidColorBrush(Color.FromRgb(0x9F, 0xB4, 0xBC)), StrokeThickness = 1.4 }, Width = 28, Height = 28, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB4, 0xBC)), HorizontalAlignment = HorizontalAlignment.Right, Cursor = Cursors.Hand, ToolTip = "Close (Esc)" };
        AutomationProperties.SetName(close, "Close Jarvis");
        close.Click += (_, _) => Close();
        Content = new Border
        {
            Margin = new Thickness(14), Padding = new Thickness(18, 8, 18, 20), CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x07, 0x10, 0x14)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, Cyan.R, Cyan.G, Cyan.B)), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Cyan, BlurRadius = 28, ShadowDepth = 0, Opacity = 0.35 },
            Child = new StackPanel { Children = { close, reactor, state, heard, said } },
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16; Top = area.Bottom - ActualHeight - 16;
        };
        State("Standing by");
    }

    private Grid Reactor()
    {
        Ellipse Ring(double size, double thickness, double opacity, DoubleCollection? dash = null) => new()
        {
            Width = size, Height = size, Stroke = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), Cyan.R, Cyan.G, Cyan.B)), StrokeThickness = thickness,
            StrokeDashArray = dash, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(),
        };
        void Spin(Ellipse ring, double seconds, bool reverse)
        {
            if (SystemParameters.ClientAreaAnimation is false) return; // Windows "show animations" off: keep the rings still
            ((RotateTransform)ring.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(reverse ? 360 : 0, reverse ? 0 : 360, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        var outer = Ring(150, 2, 0.55, [6, 4]);
        var middle = Ring(118, 6, 0.35, [1, 3]);
        var inner = Ring(86, 1.5, 0.8, [18, 6]);
        // A forever animation keeps WPF drawing frames even for a hidden or closed window, so the rings turn only while the panel shows.
        void Turn(bool on)
        {
            if (on) { Spin(outer, 22, false); Spin(middle, 14, true); Spin(inner, 9, false); }
            else foreach (var ring in new[] { outer, middle, inner }) ((RotateTransform)ring.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, null);
        }
        IsVisibleChanged += (_, e) => Turn(e.NewValue is true);
        Closed += (_, _) => Turn(false);
        var core = new Ellipse
        {
            Width = 54, Height = 54, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = pulse,
            Fill = new RadialGradientBrush(Colors.White, Color.FromArgb(0, Cyan.R, Cyan.G, Cyan.B)) { GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Cyan, 0.45), new GradientStop(Color.FromArgb(0, Cyan.R, Cyan.G, Cyan.B), 1) } },
        };
        AutomationProperties.SetName(core, "Talk to Jarvis");
        return new Grid { Width = 160, Height = 160, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Children = { outer, middle, inner, core } };
    }

    // States: Listening, Thinking, Speaking, Standing by.
    public void State(string name, string? detail = null)
    {
        hide.Stop();
        Current = name;
        state.Text = string.Join(" ", name.ToUpperInvariant().ToCharArray()); // letter-spaced label
        if (name == "Listening") { heard.Text = ""; said.Text = ""; }
        if (detail is not null) said.Text = detail;
        if (name is "Standing by" or "Thinking") Level(0);
        Reveal();
    }

    public void Heard(string text) => heard.Text = "“" + text + "”";

    public void Level(double level)
    {
        var scale = 1 + Math.Min(0.6, level * 6);
        pulse.ScaleX = pulse.ScaleY = scale;
    }

    public void HideSoon() { hide.Stop(); hide.Start(); }

    public void Reveal() { if (!IsVisible) Show(); }
}
