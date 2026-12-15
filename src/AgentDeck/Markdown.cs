using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace AgentDeck;

/// Renders the small markdown subset agents write (headings, bullets, bold, italic, inline code) into a FlowDocument.
/// <summary>Streaming text fades in word by word: segment i starts at Starts[i] (an index into the rendered text) and is Ages[i] of the way to fully shown.</summary>
internal sealed class Fade(int[] starts, double[] ages, Color color)
{
    public const double Millis = 320;
    private readonly Dictionary<int, Brush> brushes = [];
    public int First => starts[0];
    public int Segment(int position) { var i = Array.BinarySearch(starts, position); return i >= 0 ? i : ~i - 1; }
    public int End(int segment) => segment + 1 < starts.Length ? starts[segment + 1] : int.MaxValue;
    public Brush? Brush(int segment)
    {
        if (segment < 0) return null;
        if (brushes.TryGetValue(segment, out var made)) return made;
        var brush = new SolidColorBrush(color) { Opacity = ages[segment] };
        brush.BeginAnimation(System.Windows.Media.Brush.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(Math.Max(1, (1 - ages[segment]) * Millis))));
        return brushes[segment] = brush;
    }
}

internal static partial class Markdown
{
    [GeneratedRegex(@"\*\*(.+?)\*\*|__(.+?)__|`([^`]+)`|(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?!\w)")]
    private static partial Regex Inline();

    [GeneratedRegex(@"^(#{1,4})\s+(.*)$|^(\s*)([-*•]|\d+[.)])\s+(.*)$")]
    private static partial Regex Block();

    [GeneratedRegex(@"^\[code (\d+)\]$")]
    private static partial Regex CodeLine();

    /// <summary>The numbers of "[code N]" placeholders that sit on a line of their own, so Render draws that block in place.</summary>
    public static HashSet<int> CodeLines(string text, int count) =>
        text.Replace("\r", "").Split('\n').Select(l => CodeIndex(l, count)).Where(n => n > 0).ToHashSet();

    // Model text can hold "[code 99999999999]": TryParse, or the whole reply fails to render on an OverflowException. 0 means no block.
    static int CodeIndex(string line, int count) =>
        CodeLine().Match(line.Trim()) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) && n >= 1 && n <= count ? n : 0;

    /// <summary>Heading sizes for #, ##, ### and ####: a clear step above body text, never louder than the chat title.</summary>
    public static double HeadingSize(int level) => level switch { 1 => 20, 2 => 17, 3 => 15.5, _ => MainWindow.ChatSize };

    // code: bodies of the fenced blocks the caller swapped for "[code N]". A placeholder alone on its line is drawn here as a
    // monospace block instead of hiding the code in a collapsed section below the reply.
    // blockBackground: the code block sits on the bubble, which is the Control brush, so it takes the details code boxes' Canvas brush.
    public static FlowDocument Render(string text, Brush codeBackground, Fade? fade = null, IReadOnlyList<string>? code = null, Brush? blockBackground = null)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        var blockBrush = blockBackground ?? Application.Current?.TryFindResource("Canvas") as Brush ?? codeBackground;
        var offset = 0;
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            var lineStart = offset;
            offset += line.Length + 1;
            if (code is not null && CodeIndex(line, code.Count) is var n && n > 0)
            {
                doc.Blocks.Add(CodeBlock(code[n - 1], blockBrush));
                continue;
            }
            var p = new Paragraph { Margin = new Thickness(0) };
            var block = Block().Match(line);
            var body = line;
            if (block.Success && block.Groups[1].Success)
            {
                body = block.Groups[2].Value;
                var level = block.Groups[1].Length;
                p.FontWeight = FontWeights.SemiBold;
                p.FontSize = HeadingSize(level);
                p.LineHeight = p.FontSize * 1.3;
                p.Margin = new Thickness(0, level == 1 ? 10 : 8, 0, 4);
                p.Tag = "heading"; // MainWindow.HugRich leaves headings at full width
            }
            else if (block.Success)
            {
                var bullet = block.Groups[4].Value;
                p.Margin = new Thickness(14 + block.Groups[3].Length * 6, 0, 0, 0);
                p.TextIndent = -14;
                p.Inlines.Add(new Run(char.IsDigit(bullet[0]) ? bullet + " " : "•  "));
                body = block.Groups[5].Value;
            }
            AddInlines(p.Inlines, body, codeBackground, fade, lineStart + Math.Max(0, line.IndexOf(body, StringComparison.Ordinal)));
            doc.Blocks.Add(p);
        }
        return doc;
    }

    // A Section, not a Paragraph, so the bubble keeps full width for it. Wraps rather than scrolls: a FlowDocument block cannot scroll sideways.
    private static Section CodeBlock(string body, Brush background)
    {
        var size = MainWindow.ChatSize - 2;
        var paragraph = new Paragraph(new Run(body)) { Margin = new Thickness(0), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = size, LineHeight = size * 1.45 };
        return new Section(paragraph) { Background = background, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 6, 0, 6) };
    }

    internal static void AddInlines(InlineCollection inlines, string text, Brush codeBackground, Fade? fade = null, int start = 0)
    {
        var at = 0;
        foreach (Match m in Inline().Matches(text))
        {
            if (m.Index > at) Plain(inlines, text[at..m.Index], start + at, fade);
            Inline styled = m.Groups[1].Success || m.Groups[2].Success ? new Bold(new Run(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
                : m.Groups[3].Success ? new Run(m.Groups[3].Value) { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = MainWindow.ChatSize - 0.5, Background = codeBackground }
                : new Italic(new Run(m.Groups[4].Value));
            if (fade?.Brush(fade.Segment(start + m.Index + m.Length - 1)) is { } brush) styled.Foreground = brush;
            inlines.Add(styled);
            at = m.Index + m.Length;
        }
        if (at < text.Length) Plain(inlines, text[at..], start + at, fade);
    }

    // Plain text split where fade segments begin, so each newly revealed word fades in on its own.
    private static void Plain(InlineCollection inlines, string text, int start, Fade? fade)
    {
        if (fade is null || start + text.Length <= fade.First) { inlines.Add(new Run(text)); return; }
        var at = 0;
        while (at < text.Length)
        {
            var segment = fade.Segment(start + at);
            var end = Math.Clamp((segment < 0 ? fade.First : fade.End(segment)) - start, at + 1, text.Length);
            var run = new Run(text[at..end]);
            if (fade.Brush(segment) is { } brush) run.Foreground = brush;
            inlines.Add(run);
            at = end;
        }
    }
}
