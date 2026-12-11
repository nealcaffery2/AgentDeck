using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

// Colors, themes (AgentDeck, Codex, Claude), chat bubble colors and the project background picture. Theme brushes are DynamicResources,
// so replacing them here repaints the whole window.
internal static class Appearance
{
    public static readonly string[] Themes = ["AgentDeck", "Space", "Codex", "Claude"];
    public const string DefaultUserBubble = "#2F6FEB";

    private static readonly Dictionary<string, string[]> Palettes = new()
    {
        //                         Canvas     Panel      Control    Line       Text       Muted      Accent
        ["AgentDeck"] = ["#141719", "#1B2022", "#272E31", "#384145", "#E7EFEC", "#A6B5B1", "#91E6BC"],
        ["Space"] = ["#070B1A", "#0E1428", "#18203D", "#2A3358", "#E8ECFF", "#9AA3C7", "#8FD3FF"],
        ["Codex"] = ["#121212", "#1B1B1B", "#2A2A2A", "#3A3A3A", "#F2F2F2", "#A3A3A3", "#8AB4FF"],
        ["Claude"] = ["#262624", "#30302E", "#3B3B38", "#4A4944", "#F5F4EE", "#B0AEA5", "#D97757"],
    };
    private static readonly string[] Keys = ["Canvas", "Panel", "Control", "Line", "Text", "Muted", "Mint"];

    public static Color? Parse(string? hex)
    {
        try { return string.IsNullOrWhiteSpace(hex) ? null : (Color)ColorConverter.ConvertFromString(hex.Trim()); }
        catch (FormatException) { return null; }
    }

    public static void Apply(Window window, string theme, string? backgroundImage)
    {
        var colors = (Palettes.GetValueOrDefault(theme) ?? Palettes["AgentDeck"]).Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
        var picture = Picture(backgroundImage);
        for (var i = 0; i < Keys.Length; i++)
        {
            var color = colors[i];
            // With a background picture the side panels turn slightly see-through so the picture shows around the chat.
            if (picture is not null && Keys[i] == "Panel") color.A = 0xD0;
            Application.Current.Resources[Keys[i]] = new SolidColorBrush(color);
        }
        if (picture is null) { window.ClearValue(Window.BackgroundProperty); return; }
        var size = new Rect(0, 0, picture.PixelWidth, picture.PixelHeight);
        var shaded = new DrawingGroup();
        shaded.Children.Add(new GeometryDrawing(new SolidColorBrush(colors[0]), null, new RectangleGeometry(size)));
        var image = new DrawingGroup { Opacity = 0.32 };
        image.Children.Add(new ImageDrawing(picture, size));
        shaded.Children.Add(image);
        var brush = new DrawingBrush(shaded) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        window.Background = brush;
    }

    private static BitmapImage? Picture(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 1920;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException) { return null; }
    }

    public static Color UserBubble(Settings settings) => Parse(settings.UserBubble) ?? Parse(DefaultUserBubble)!.Value;

    /// <summary>Black or white, whichever reads better on this background.</summary>
    public static Brush ReadableOn(Color background) =>
        0.299 * background.R + 0.587 * background.G + 0.114 * background.B > 150 ? Brushes.Black : Brushes.White;
}
