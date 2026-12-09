using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace AgentDeck;

/// Renders the small markdown subset agents write (headings, bullets, bold, italic, inline code) into a FlowDocument.
internal static partial class Markdown
{
    [GeneratedRegex(@"\*\*(.+?)\*\*|__(.+?)__|`([^`]+)`|(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?!\w)")]
    private static partial Regex Inline();

    [GeneratedRegex(@"^(#{1,4})\s+(.*)$|^(\s*)([-*•]|\d+[.)])\s+(.*)$")]
    private static partial Regex Block();

    public static FlowDocument Render(string text, Brush codeBackground)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            var p = new Paragraph { Margin = new Thickness(0) };
            var block = Block().Match(line);
            var body = line;
            if (block.Success && block.Groups[1].Success)
            {
                body = block.Groups[2].Value;
                p.FontWeight = FontWeights.SemiBold;
                p.FontSize = MainWindow.ChatSize; p.FontWeight = FontWeights.SemiBold;
                p.Margin = new Thickness(0, 6, 0, 2);
            }
            else if (block.Success)
            {
                var bullet = block.Groups[4].Value;
                p.Margin = new Thickness(14 + block.Groups[3].Length * 6, 0, 0, 0);
                p.TextIndent = -14;
                p.Inlines.Add(new Run(char.IsDigit(bullet[0]) ? bullet + " " : "•  "));
                body = block.Groups[5].Value;
            }
            AddInlines(p.Inlines, body, codeBackground);
            doc.Blocks.Add(p);
        }
        return doc;
    }

    internal static void AddInlines(InlineCollection inlines, string text, Brush codeBackground)
    {
        var at = 0;
        foreach (Match m in Inline().Matches(text))
        {
            if (m.Index > at) inlines.Add(new Run(text[at..m.Index]));
            if (m.Groups[1].Success || m.Groups[2].Success)
                inlines.Add(new Bold(new Run(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)));
            else if (m.Groups[3].Success)
                inlines.Add(new Run(m.Groups[3].Value) { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = MainWindow.ChatSize - 0.5, Background = codeBackground });
            else
                inlines.Add(new Italic(new Run(m.Groups[4].Value)));
            at = m.Index + m.Length;
        }
        if (at < text.Length) inlines.Add(new Run(text[at..]));
    }
}
