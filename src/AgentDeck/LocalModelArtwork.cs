using System.Windows;
using System.Windows.Media.Imaging;

namespace AgentDeck;

internal static class LocalModelArtwork
{
    private const int Columns = 7;
    private const int Rows = 4;
    private const int Size = 64;
    private const int Fallback = Columns * Rows - 1;

    // Model IDs in atlas order, from left to right and then top to bottom.
    internal static IReadOnlyList<string> ModelNames { get; } = Array.AsReadOnly<string>(
    [
        "agent-gemma4-12b:latest",
        "agent-gemma4-26b:latest",
        "agent-glm4.7-flash:latest",
        "agent-qwen3.6-35b:latest",
        "agent-qwen3.8-27b:latest",
        "agentdeck-reviewer-qwen-v2:latest",
        "agentdeck-reviewer-qwen:latest",
        "batiai/qwen4-35b:iq3",
        "deepseek-r1:14b",
        "deepseek-r1:8b",
        "gemma4-creative-q6:latest",
        "hf.co/bartowski/gemma-4-12B-it-GGUF:Q6_K",
        "hf.co/bartowski/Qwen_Qwen3.6-35B-A3B-GGUF:Q3_K_S",
        "hf.co/bartowski/Qwen3.8-27B-GGUF:IQ3_XXS",
        "huihui_ai/deepseek-r1-abliterated:8b",
        "huihui_ai/gemma-4-abliterated:12b",
        "huihui_ai/gemma-4-abliterated:26b",
        "huihui_ai/glm-4.7-flash-abliterated:latest",
        "huihui_ai/Qwen3.6-abliterated:35b",
        "huihui_ai/Qwen3.8-abliterated:27b",
        "local-assistant-qwen:latest",
        "qwen3.5:4b",
        "qwen3.5:9b",
        "qwen36-coding-q3:latest",
        "qwen38-reasoning-iq3:latest",
        "qwen4:35b-a3b",
        "qwen9b-agent:latest",
    ]);

    private static readonly BitmapSource[] Icons = LoadIcons();
    private static readonly Dictionary<string, BitmapSource> ByName = ModelNames
        .Select((name, index) => (name, Icon: Icons[index]))
        .ToDictionary(entry => entry.name, entry => entry.Icon, StringComparer.OrdinalIgnoreCase);

    internal static BitmapSource IconFor(string modelName) => ByName.GetValueOrDefault(modelName, Icons[Fallback]);

    private static BitmapSource[] LoadIcons()
    {
        var atlas = new BitmapImage(new Uri("pack://application:,,,/AgentDeck;component/artwork/local-models.png"));
        var icons = new BitmapSource[Columns * Rows];
        for (var index = 0; index < icons.Length; index++)
        {
            var icon = new CroppedBitmap(atlas, new Int32Rect(index % Columns * Size, index / Columns * Size, Size, Size));
            icon.Freeze();
            icons[index] = icon;
        }
        return icons;
    }
}
