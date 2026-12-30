using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace AgentDeck;

/// <summary>How a reel's captions look. Colors are RRGGBB. Accent is for the word being said, a new color per phrase when there are several; Key puts it on the phrase's main word instead.
/// Whole shows the phrase at once, otherwise words join as they are spoken. Hold keeps every word in its final place while they join. Strip is a band behind the line.</summary>
internal sealed record CaptionStyle(string Id, string Name, bool Hype, string Font, double Size, int Words, int Chars, double Tracking, string Fill, string[] Accent,
    bool Upper = false, bool Slant = false, bool Whole = false, bool Hold = false, bool Key = false, bool Pop = false, string? Box = null, double Stroke = 0, string Edge = "000000", double Drop = 0,
    string? Glow = null, string? Strip = null, double Tilt = 0, double Wobble = 0, double Grow = 1);

/// <summary>Draws caption styles as shapes in a subtitle file. The letters are measured here, so boxes fit their word and one line stays one line on every PC.</summary>
internal static class ReelCaptions
{
    internal static readonly CaptionStyle[] Styles =
    [
        new("focus", "Focus", false, "Bold", 82, 3, 20, -0.035, "FFFFFF", ["2D5BFF"], Box: "FFFFFF"),
        new("focus-white", "Focus white", false, "Bold", 82, 3, 20, -0.035, "FFFFFF", ["FFFFFF"], Box: "0A0A0A"),
        new("velocity", "Velocity", false, "Black", 88, 3, 20, -0.035, "FFFFFF", ["FFE93B"], Upper: true, Slant: true),
        new("ember", "Ember", false, "Bold", 112, 2, 15, -0.065, "F0D9B8", ["F0D9B8"], Whole: true),
        new("form", "Form", false, "Light", 82, 3, 20, -0.03, "FFFFFF", ["FFFFFF"], Whole: true, Key: true),
        new("magazine", "Magazine", false, "SemiBold", 78, 4, 20, -0.03, "FFFFFF", ["D9F24B"], Whole: true, Key: true),
        new("elevate", "Elevate", false, "Serif", 104, 3, 20, -0.01, "FFFFFF", ["F5D36B"], Key: true),
        new("punch", "Punch", true, "Punch", 92, 3, 16, 0, "FFFFFF", ["FFD93D"], Upper: true, Hold: true, Pop: true, Stroke: 9, Drop: 6),
        new("blocks", "Blocks", true, "Punch", 84, 3, 16, 0, "FFFFFF", ["E5322D", "7C3AED", "2563EB", "16A34A"], Upper: true, Whole: true, Box: "FFFFFF", Drop: 4),
        new("challenge", "Challenge", true, "Cartoon", 104, 2, 14, 0.02, "FFFFFF", ["FFE600", "00E5FF", "FF3DA5"], Upper: true, Hold: true, Pop: true, Stroke: 11, Drop: 7, Grow: 1.12),
        new("comic", "Comic", true, "Comic", 116, 2, 15, 0.03, "FFFFFF", ["FFE600"], Upper: true, Hold: true, Pop: true, Stroke: 8, Drop: 8, Wobble: 3),
        new("neon", "Neon", true, "Punch", 86, 3, 16, 0, "FFFFFF", ["7CFF4F"], Upper: true, Hold: true, Glow: "7CFF4F"),
        new("tape", "Tape", true, "Punch", 70, 3, 18, 0, "111111", ["111111"], Upper: true, Whole: true, Strip: "FFE14D", Tilt: 3),
        new("fire", "Fire", true, "Cartoon", 104, 2, 14, 0.01, "FFE38A", ["FFFFFF"], Upper: true, Hold: true, Pop: true, Stroke: 6, Edge: "7A1500", Drop: 6, Glow: "FF6A00", Grow: 1.06),
    ];
    internal static CaptionStyle? Find(string id) => Styles.FirstOrDefault(s => s.Id == id);

    private sealed record Drawn(string Shape, double Width);
    private static readonly HashSet<string> Small = new("a an and are as at be but by for from he her his i if in is it its me my no not of on or our she so that the their them they this to up was we were what when who will with you your".Split(' '));

    /// <summary>One phrase, from its first word to end, as subtitle events. X and y are the middle of the line and room is the width it may use.</summary>
    internal static void Phrase(StringBuilder file, CaptionStyle style, IReadOnlyList<ReelWord> words, double end, int number, double x, double y, double room)
    {
        var texts = words.Select(w => w.Text.TrimEnd(',', ';', ':', '.') is { Length: > 0 } bare ? bare : w.Text).Select(t => style.Upper ? t.ToUpper(CultureInfo.CurrentCulture) : t).ToArray();
        var key = style.Key ? KeyWord(texts) : -1;
        var size = style.Size;
        var drawn = Draw(size);
        double gap = size * (style.Strip is not null ? 0.26 : style.Tracking < -0.05 ? 0.22 : 0.3) + style.Stroke, all = drawn.Sum(d => d.Width) + gap * (drawn.Length - 1);
        if (all > room) { size *= room / all; drawn = Draw(size); gap *= room / all; }
        Drawn[] Draw(double at) => [.. texts.Select((t, n) => style.Id == "form" && n == key ? Letters(t, "Black", at, -0.05, true) : Letters(t, style.Font, at, style.Tracking, style.Slant))];

        var accent = style.Accent[number % style.Accent.Length];
        for (var n = 0; n < words.Count; n++)
        {
            double from = words[n].Start, to = n + 1 < words.Count ? words[n + 1].Start : end;
            if (to <= from) continue;
            int seen = style.Whole ? words.Count : n + 1, placed = style.Whole || style.Hold ? words.Count : n + 1;
            var wide = drawn.Take(placed).Sum(d => d.Width) + gap * (placed - 1);
            var left = -wide / 2;
            var tilt = style.Tilt * (number % 2 == 0 ? 1 : -1);
            if (style.Strip is { } strip) Event(0, x, y, strip, Box(wide + size * 0.6, size * 1.3, 0), $"\\frz{Num(tilt)}");
            for (var i = 0; i < seen; i++)
            {
                double middle = left + drawn[i].Width / 2, turn = tilt * Math.PI / 180, cx = x + middle * Math.Cos(turn), cy = y - middle * Math.Sin(turn);
                left += drawn[i].Width + gap;
                bool now = i == n, lit = style.Key ? i == key : now, fresh = style.Whole ? n == 0 : now;
                var spin = tilt + (style.Wobble > 0 ? ((number * 7 + i * 5) % 7 - 3) / 3.0 * style.Wobble : 0);
                var grow = now ? style.Grow * 100 : 100;
                var move = (spin != 0 ? $"\\frz{Num(spin)}" : "") + (style.Pop && fresh ? $"\\fscx68\\fscy68\\t(0,90,\\fscx{Num(grow * 1.07)}\\fscy{Num(grow * 1.07)})\\t(90,170,\\fscx{Num(grow)}\\fscy{Num(grow)})" : grow != 100 ? $"\\fscx{Num(grow)}\\fscy{Num(grow)}" : "");
                var boxed = lit && style.Box is not null;
                var glow = style.Glow is { } g && (lit || style.Stroke > 0) ? g : null;
                if (boxed) Event(1, cx, cy + (style.Upper ? 0 : size * 0.05), accent, Box(drawn[i].Width + size * 0.26, size * 1.2, size * 0.08), move);
                else if (glow is not null) Event(1, cx, cy, glow, drawn[i].Shape, move + $"\\bord{Num(style.Stroke + 6)}\\3c{Ink(glow)}\\blur16");
                else if (style.Stroke == 0 && style.Strip is null) Event(1, cx, cy + 4, "000000", drawn[i].Shape, move + "\\bord3\\3c&H000000&\\blur9\\alpha&H50&");
                if (style.Drop > 0 && !boxed) Event(2, cx, cy + style.Drop, style.Edge, drawn[i].Shape, move + $"\\bord{Num(style.Stroke)}\\3c{Ink(style.Edge)}");
                Event(3, cx, cy, boxed ? style.Box! : lit ? accent : style.Fill, drawn[i].Shape, move + (style.Stroke > 0 ? $"\\bord{Num(style.Stroke)}\\3c{Ink(style.Edge)}" : "") + (fresh && !style.Pop ? "\\alpha&H66&\\t(0,60,\\alpha&H00&)" : ""));
            }
            void Event(int layer, double cx, double cy, string color, string shape, string more) => file.Append(CultureInfo.InvariantCulture,
                $"Dialogue: {layer},{ReelEditor.Clock(from)},{ReelEditor.Clock(to)},Draw,,0,0,0,,{{\\pos({Num(cx)},{Num(cy)})\\c{Ink(color)}{more}\\p3}}{shape}{{\\p0}}\n");
        }
    }

    /// <summary>The word a phrase is about: one with a number in it, or else the longest one that says something.</summary>
    private static int KeyWord(string[] texts)
    {
        var (best, most) = (-1, 4);
        for (var n = 0; n < texts.Length; n++)
        {
            var weight = texts[n].Any(char.IsDigit) ? 99 : Small.Contains(texts[n].ToLowerInvariant()) ? 0 : texts[n].Count(char.IsLetter);
            if (weight > most) (best, most) = (n, weight);
        }
        return best;
    }

    /// <summary>A word as an outline around its own middle. Letters the caption font does not have come from Segoe UI.</summary>
    private static Drawn Letters(string text, string font, double size, double tracking, bool slant)
    {
        var face = new Typeface(Family(font), FontStyles.Normal, font switch { "Bold" => FontWeights.Bold, "SemiBold" => FontWeights.SemiBold, _ => FontWeights.Normal }, FontStretches.Normal);
        FormattedText Set(string part) => new(part, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, 1);
        var word = Set(text);
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        var width = word.WidthIncludingTrailingWhitespace;
        // Joined scripts such as Arabic must be set as one piece; only separate letters can be moved closer.
        if (text.All(c => c < 0x530)) for (var i = 0; i < text.Length; i++) all.Children.Add(Set(text[i..(i + 1)]).BuildGeometry(new(Set(text[..(i + 1)]).WidthIncludingTrailingWhitespace - Set(text[i..(i + 1)]).WidthIncludingTrailingWhitespace + i * tracking * size, 0)));
        else { all.Children.Add(word.BuildGeometry(new(0, 0))); tracking = 0; }
        width += Math.Max(0, text.Length - 1) * tracking * size;
        // Centred on capital letters, so a line of lowercase words does not bob up and down.
        var capital = Set("H").BuildGeometry(new(0, 0)).Bounds;
        var place = new Matrix(1, 0, slant ? -0.2 : 0, 1, 0, 0);
        place.TranslatePrepend(-width / 2, -(capital.Top + capital.Bottom) / 2);
        var shape = new StringBuilder();
        foreach (var figure in all.GetFlattenedPathGeometry(0.15, ToleranceType.Absolute).Figures)
        {
            Point(figure.StartPoint, 'm');
            var first = true;
            foreach (var point in figure.Segments.SelectMany(s => s switch { PolyLineSegment many => many.Points, LineSegment one => (IEnumerable<Point>)[one.Point], _ => [] })) { Point(point, first ? 'l' : ' '); first = false; }
        }
        return new(shape.ToString().Trim(), width);
        void Point(Point at, char kind)
        {
            at = place.Transform(at);
            if (kind != ' ') shape.Append(' ').Append(kind);
            shape.Append(CultureInfo.InvariantCulture, $" {Math.Round(at.X * 4)} {Math.Round(at.Y * 4)}");
        }
    }

    private static FontFamily Family(string font)
    {
        _ = Application.Current; // makes pack addresses work when no window has opened yet
        return font is "Bold" or "SemiBold"
            ? new(new Uri("pack://application:,,,/AgentDeck;component/Fonts/"), "./#Inter, Segoe UI")
            : new(new Uri("pack://application:,,,/AgentDeck;component/Phone/captions/"), $"./#Caption {font}, Segoe UI");
    }

    private static string Box(double width, double height, double round)
    {
        string N(double value) => Math.Round(value * 4).ToString(CultureInfo.InvariantCulture);
        double r = width / 2, b = height / 2, c = round * 0.45, x = r - round, y = b - round;
        if (round == 0) return $"m {N(-r)} {N(-b)} l {N(r)} {N(-b)} {N(r)} {N(b)} {N(-r)} {N(b)}";
        return $"m {N(-x)} {N(-b)} l {N(x)} {N(-b)} b {N(r - c)} {N(-b)} {N(r)} {N(c - b)} {N(r)} {N(-y)} l {N(r)} {N(y)} b {N(r)} {N(b - c)} {N(r - c)} {N(b)} {N(x)} {N(b)} l {N(-x)} {N(b)} b {N(c - r)} {N(b)} {N(-r)} {N(b - c)} {N(-r)} {N(y)} l {N(-r)} {N(-y)} b {N(-r)} {N(c - b)} {N(c - r)} {N(-b)} {N(-x)} {N(-b)}";
    }

    private static string Ink(string rgb) => $"&H{rgb[4..6]}{rgb[2..4]}{rgb[0..2]}&";
    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
