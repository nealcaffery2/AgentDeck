using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

internal static class ModelIcons
{
    private static readonly Lazy<BitmapSource[]> BaseIcons = new(() => ReadAtlas("local-models"));
    private static readonly Lazy<BitmapSource[]> CloudIcons = new(() => ReadAtlas("cloud-models"));

    private static readonly string[] CloudModels =
    [
        "gpt-6.2-sol", "gpt-6.2-astra", "gpt-6.1-terra", "gpt-6.1-sol",
        "gpt-6-astra", "gpt-6-sol", "gpt-6-luna", "gpt-5.6-luna",
        "gpt-5.6-sol", "gpt-5.6-terra", "claude haiku", "claude fable",
        "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5", "claude-fable-5-2",
    ];

    internal static bool IsCodex(string name) => name == "Codex" || name.StartsWith("Codex · ", StringComparison.Ordinal);
    internal static string? CodexId(string name) => name.StartsWith("Codex · ", StringComparison.Ordinal) ? name[8..] : null;

    internal static FrameworkElement Badge(string model, double size)
    {
        var (cloud, index) = Slot(model);
        var image = new Image
        {
            Source = (cloud ? CloudIcons : BaseIcons).Value[index],
            Width = size, Height = size, ToolTip = DisplayName(model), SnapsToDevicePixels = true
        };
        // Variants outside the atlas retain their family silhouette and get a stable two-color swatch.
        var variant = CodexId(model) is not null || model.StartsWith("claude-", StringComparison.OrdinalIgnoreCase) ||
            model.StartsWith("Ollama · ", StringComparison.Ordinal) && model is not ("Ollama · qwen3.5:4b" or "Ollama · qwen3.5:9b");
        if (size < 16 || cloud || !variant) return image;
        var mark = SHA256.HashData(Encoding.UTF8.GetBytes(model.ToLowerInvariant()));
        var colors = new[] { Colors.Cyan, Colors.Gold, Colors.LimeGreen, Colors.White, Colors.HotPink, Colors.SkyBlue, Colors.OrangeRed, Colors.Violet };
        var swatch = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var value in mark.Take(2))
            swatch.Children.Add(new Border { Width = 3, Height = 4, Background = new SolidColorBrush(colors[value % colors.Length]) });
        var badge = new Grid { Width = size, Height = size, ToolTip = image.ToolTip };
        badge.Children.Add(image);
        badge.Children.Add(new Border
        {
            Child = swatch, BorderThickness = new Thickness(1), BorderBrush = Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom
        });
        return badge;
    }

    internal static string DisplayName(string model)
    {
        if (model.StartsWith("Ollama · ", StringComparison.Ordinal)) return model[9..];
        var name = CodexId(model) ?? model;
        var parts = name.Split('-', 3);
        if (parts.Length == 3 && parts[0].Equals("gpt", StringComparison.OrdinalIgnoreCase))
            return $"GPT-{parts[1]} {CultureInfo.InvariantCulture.TextInfo.ToTitleCase(parts[2].Replace('-', ' '))}";
        return name.ToLowerInvariant() switch
        {
            "claude-opus-5-5" => "Claude Opus 5.5",
            "claude-sonnet-5-5" => "Claude Sonnet 5.5",
            "claude-haiku-5-5" => "Claude Haiku 5.5",
            "claude-fable-5-2" => "Claude Fable 5.2",
            "claude opus" => "Claude Opus",
            "claude sonnet" => "Claude Sonnet",
            "claude haiku" => "Claude Haiku",
            "claude fable" => "Claude Fable",
            "droid" => "Factory droid",
            _ => name,
        };
    }

    internal static (bool Cloud, int Index) Slot(string model)
    {
        var name = model.ToLowerInvariant();
        if (!name.StartsWith("ollama · ", StringComparison.Ordinal))
        {
            var index = Array.IndexOf(CloudModels, name.StartsWith("codex · ", StringComparison.Ordinal) ? name[8..] : name);
            if (index >= 0) return (true, index);
            if (name.StartsWith("claude", StringComparison.Ordinal))
            {
                if (name.Contains("haiku")) return (true, 10);
                if (name.Contains("fable")) return (true, 11);
                return (false, name.Contains("opus") ? 3 : name.Contains("sonnet") ? 4 : 2);
            }
            if (IsCodex(model) || name.StartsWith("gpt-", StringComparison.Ordinal)) return (false, 1);
            if (name == "smart routing") return (false, 0);
            if (name == "hermes") return (false, 5);
            if (name is "factory droid" or "droid") return (false, 6);
        }
        return (false, name switch
        {
            "ollama · qwen3.5:4b" => 7,
            "ollama · qwen3.5:9b" => 8,
            _ when name.Contains("qwen3.6") || name.Contains("qwen36") => 9,
            _ when name.Contains("qwen3.8") || name.Contains("qwen38") => 10,
            _ when name.Contains("qwen4") => 11,
            _ when name.Contains("gemma") => 12,
            _ when name.Contains("deepseek") => 13,
            _ when name.Contains("glm") => 14,
            _ when name.Contains("qwen3.5") || name.Contains("qwen9b") => 8,
            _ => 15,
        });
    }

    private static BitmapSource[] ReadAtlas(string name)
    {
        var uri = new Uri($"pack://application:,,,/AgentDeck;component/Assets/{name}.png");
        var bitmap = new BitmapImage(uri);
        bitmap.Freeze();
        var tiles = new BitmapSource[16];
        // All 16 tiles fit a 303px grid after the transparent outer margin.
        for (var i = 0; i < tiles.Length; i++)
        {
            var tile = new CroppedBitmap(bitmap, new Int32Rect(21 + i % 4 * 303, 28 + i / 4 * 303, 303, 303));
            tile.Freeze();
            tiles[i] = tile;
        }
        return tiles;
    }
}
