using System.IO;
using System.Windows.Media;
using AgentDeck;

/// <summary>UX sweep: contrast on the accent, file cards for paths with spaces, the working dots, inline code and headings. Pure logic, no window.</summary>
internal static class SweepUxChecks
{
    public static Task RunAsync()
    {
        // Contrast: every theme's accent gets readable text, and ReadableOn follows WCAG, not a brightness guess.
        Require(Math.Abs(Appearance.Contrast(Colors.Black, Colors.White) - 21) < 0.01 && Math.Abs(Appearance.Contrast(Colors.Red, Colors.Red) - 1) < 0.001, "WCAG contrast runs from 1 to 21");
        var weak = new List<string>();
        foreach (var theme in Appearance.Themes)
        {
            var c = Appearance.Palette(theme).Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
            if (Appearance.Contrast(Appearance.OnAccent(c[0], c[4], c[6]), c[6]) < 4.5) weak.Add(theme);
        }
        Require(weak.Count == 0, "Text on the accent (own bubble, Send arrow, primary buttons) reaches 4.5:1 in every theme" + (weak.Count > 0 ? ": " + string.Join(", ", weak) : ""));
        var sunflower = Appearance.Palette("Sunflower").Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray();
        Require(Appearance.OnAccent(sunflower[0], sunflower[4], sunflower[6]) != sunflower[0], "A light theme's canvas color is not used on its light accent");
        Require(((SolidColorBrush)Appearance.ReadableOn(Color.FromRgb(0x25, 0x63, 0xEB))).Color == Colors.White && ((SolidColorBrush)Appearance.ReadableOn(Color.FromRgb(0x91, 0xE6, 0xBC))).Color == Colors.Black,
            "ReadableOn picks white on blue and black on mint");

        // File cards: paths with spaces, quoted or on their own line, markdown targets and file:/// links are all found.
        var named = MainWindow.NamedPaths("""
            Saved `C:\Users\me\My Docs\report final.pdf`.
            Also "D:\out\two words.docx" and [deck](E:\Talks\q4 deck.pptx)
            C:\Exports\summary sheet.xlsx
            - C:\Exports\chart one.png
            Link: file:///C:/Users/me/My%20Videos/clip%201.mp4
            Plain C:\tools\run.txt, done.
            """).ToArray();
        string[] expected = [@"C:\Users\me\My Docs\report final.pdf", @"D:\out\two words.docx", @"E:\Talks\q4 deck.pptx", @"C:\Exports\summary sheet.xlsx", @"C:\Exports\chart one.png", @"C:\Users\me\My Videos\clip 1.mp4", @"C:\tools\run.txt"];
        var missing = expected.Where(e => !named.Contains(e, StringComparer.OrdinalIgnoreCase)).ToArray();
        Require(missing.Length == 0, "Paths with spaces, quoted, backticked, bulleted, as link targets and file:/// links get file cards" + (missing.Length > 0 ? ": missing " + string.Join(" | ", missing) : ""));
        Require(!named.Any(n => n.StartsWith("Users", StringComparison.OrdinalIgnoreCase) || n.Contains('%')), "A file:/// link is decoded once, not also read as a broken plain path");
        if (OperatingSystem.IsWindows())
        {
            var folder = Path.Combine(Path.GetTempPath(), "agentdeck sweep " + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "handed file.txt");
            File.WriteAllText(file, "x");
            try { Require(MainWindow.HandedFiles($"Done. It is at\n{file}\n").Contains(file, StringComparer.OrdinalIgnoreCase), "A real file whose path has spaces is handed back as a card"); }
            finally { Directory.Delete(folder, true); }
        }
        Require(MainWindow.Runnable(@"C:\x\setup.EXE") && MainWindow.Runnable(@"C:\x\a.ps1") && MainWindow.Runnable(@"C:\x\b.lnk") && !MainWindow.Runnable(@"C:\x\report.pdf") && !MainWindow.Runnable(@"C:\x\notes.txt"),
            "Programs and scripts ask before opening from a file card; documents open directly");

        // Working dots: one 1.2 s cycle, each dot peaks once and the cycle closes on itself, so the four never drift.
        Require(Math.Abs(MainWindow.DotLevel(0) - 0.25) < 1e-9 && Math.Abs(MainWindow.DotLevel(0.3) - 1) < 1e-9 && Math.Abs(MainWindow.DotLevel(0.6) - 0.25) < 1e-9
            && Math.Abs(MainWindow.DotLevel(1.2) - MainWindow.DotLevel(0)) < 1e-9 && Math.Abs(MainWindow.DotLevel(-0.3) - MainWindow.DotLevel(0.9)) < 1e-9, "Dot pulse is periodic in the 1.2 s cycle and peaks 0.3 s in");

        // Markdown: code on its own line is drawn in place, headings step up in size.
        Require(Markdown.CodeLines("Run this:\n[code 1]\nthen [code 2] inline\n  [code 3]  \n[code 9]", 3).SetEquals([1, 3]), "Only placeholders alone on a line are drawn in place; mid-sentence ones keep a section");
        Require(Markdown.HeadingSize(1) > Markdown.HeadingSize(2) && Markdown.HeadingSize(2) > Markdown.HeadingSize(3) && Markdown.HeadingSize(3) > MainWindow.ChatSize && Markdown.HeadingSize(4) == MainWindow.ChatSize,
            "Headings render larger than body text, H1 largest");
        return Task.CompletedTask;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
