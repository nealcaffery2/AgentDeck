using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Whisper.net;

namespace AgentDeck;

/// <summary>What to do with someone's own footage. Clips are files in the factory folder, in the order they play. Pace: tight, natural or whole. Captions: bold, box, clean or none.
/// Drop is the lines left out and Fix the captions they retyped, both by the line's number across all clips.</summary>
internal sealed record FactoryReel(string[] Clips, string Captions = "bold", string Pace = "natural", string Frame = "fill", string Title = "", int[]? Drop = null, Dictionary<int, string>? Fix = null);

/// <summary>A word and when it is said, in seconds.</summary>
internal sealed record ReelWord(string Text, double Start, double End);

/// <summary>What one clip is and what is said in it. Sound is how loud each hundredth of a second is, in decibels.</summary>
internal sealed record ReelClip(double Seconds, int Width, int Height, double Fps, string? Transfer, bool HasSound, ReelWord[] Words, float[] Sound);

/// <summary>Turns raw footage into a finished reel on this PC: cuts the dead air, fits the shape, burns in captions and levels the sound. FFmpeg does the video and Whisper the words, so nothing is sent anywhere.</summary>
internal static partial class ReelEditor
{
    internal static readonly string[] Kinds = [".mp4", ".mov", ".m4v", ".webm", ".mkv", ".avi"];
    internal static bool Ready => ToolPath.Find("ffmpeg") is not null && ToolPath.Find("ffprobe") is not null;
    internal const string Missing = "Making reels needs FFmpeg on this PC. Install it from ffmpeg.org, then restart AgentDeck.";
    private const double Before = 0.14, After = 0.24; // speech fades in and out: a cut right at a word's edge clips it

    internal static (int Width, int Height) Size(string shape) => shape switch { "wide" => (1920, 1080), "square" => (1080, 1080), _ => (1080, 1920) };

    // ---------- looking at a clip ----------

    /// <summary>The clip's size as it plays (phones store tall video on its side), length, speed and colour, without its words.</summary>
    internal static async Task<ReelClip> ProbeAsync(string clip, CancellationToken ct)
    {
        var said = new StringBuilder();
        var (code, _) = await LightEngine.StartAsync(ToolPath.Find("ffprobe") ?? throw new InvalidOperationException(Missing), ["-v", "error", "-protocol_whitelist", "file", "-show_streams", "-show_format", "-of", "json", clip], line => { lock (said) said.AppendLine(line); }, ct);
        const string unread = "That file could not be read as a video.";
        try
        {
            using var json = JsonDocument.Parse(code == 0 ? said.ToString() : "{}");
            var streams = json.RootElement.TryGetProperty("streams", out var all) ? all.EnumerateArray().ToArray() : [];
            static string? Text(JsonElement e, string key) => e.TryGetProperty(key, out var v) ? v.ToString() : null;
            var video = streams.FirstOrDefault(s => Text(s, "codec_type") == "video");
            if (video.ValueKind != JsonValueKind.Object || !double.TryParse(Text(json.RootElement.GetProperty("format"), "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds < 0.2) throw new InvalidOperationException(unread);
            int width = video.GetProperty("width").GetInt32(), height = video.GetProperty("height").GetInt32();
            var turned = video.TryGetProperty("side_data_list", out var side) && side.EnumerateArray().Any(s => s.TryGetProperty("rotation", out var r) && Math.Abs(r.GetDouble()) % 180 == 90);
            var rate = (Text(video, "avg_frame_rate") ?? "").Split('/') is [var up, var down] && double.TryParse(up, CultureInfo.InvariantCulture, out var u) && double.TryParse(down, CultureInfo.InvariantCulture, out var d) && u > 0 && d > 0 ? u / d : 30;
            return new(seconds, turned ? height : width, turned ? width : height, rate, Text(video, "color_transfer"), streams.Any(s => Text(s, "codec_type") == "audio" && Text(s, "codec_name") is not (null or "unknown")), [], []);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException) { throw new InvalidOperationException(unread); }
    }

    /// <summary>One frame, small, for the page. Its colours match the finished reel.</summary>
    internal static async Task PosterAsync(string clip, ReelClip facts, CancellationToken ct) =>
        await FfmpegAsync(Path.GetDirectoryName(clip)!, ["-ss", Num(Math.Min(1, facts.Seconds / 3)), "-i", clip, "-frames:v", "1", "-vf", $"scale=-2:960{Colour(facts)}", "-q:v", "4", clip + ".jpg"], _ => { }, "a picture from that clip", ct);

    /// <summary>Everything about a clip, with its words. Listening takes a while, so the answer is kept next to the clip and used again.</summary>
    internal static async Task<ReelClip> ListenAsync(string clip, Action<string> say, CancellationToken ct)
    {
        if (Heard(clip) is { } before) return before;
        var facts = await ProbeAsync(clip, ct);
        if (facts.HasSound)
        {
            say("Listening to what is said");
            var pcm = clip + ".pcm";
            try
            {
                await FfmpegAsync(Path.GetDirectoryName(clip)!, ["-i", clip, "-map", "0:a:0", "-ac", "1", "-af", "aresample=16000:async=1:first_pts=0", "-f", "s16le", pcm], _ => { }, "the sound", ct);
                var bytes = await File.ReadAllBytesAsync(pcm, ct);
                var samples = new float[bytes.Length / 2];
                for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
                await MainWindow.EnsureVoiceModelAsync();
                facts = facts with { Sound = Loudness(samples), Words = await Task.Run(() => WordsAsync(samples, ct), ct) };
            }
            finally { try { File.Delete(pcm); } catch (IOException) { } }
        }
        await File.WriteAllTextAsync(clip + ".json", JsonSerializer.Serialize(facts), ct);
        return facts;
    }

    /// <summary>What was heard in a clip earlier, or null.</summary>
    internal static ReelClip? Heard(string clip)
    {
        try { return File.Exists(clip + ".json") ? JsonSerializer.Deserialize<ReelClip>(File.ReadAllText(clip + ".json")) : null; }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    private static async Task<ReelWord[]> WordsAsync(float[] samples, CancellationToken ct)
    {
        // Aligned timing: Whisper's plain word times drift by up to half a second, too far to cut or caption on.
        using var whisper = WhisperFactory.FromPath(MainWindow.VoiceModel, new WhisperFactoryOptions { UseDtwTimeStamps = true, HeadsPreset = WhisperAlignmentHeadsPreset.BaseEn });
        using var processor = whisper.CreateBuilder().WithLanguage("en").WithTokenTimestamps().Build();
        var words = new List<(string Text, double Start, double End)>();
        await foreach (var segment in processor.ProcessAsync(samples, ct))
            foreach (var token in segment.Tokens)
            {
                if (token.Text is not { Length: > 0 } text || text.StartsWith("[_", StringComparison.Ordinal) || text.StartsWith("<|", StringComparison.Ordinal)) continue;
                double start = (token.DtwTimestamp >= 0 ? token.DtwTimestamp : token.Start) / 100.0, end = token.End / 100.0;
                if (text[0] == ' ' || words.Count == 0) words.Add((text.Trim(), start, end));
                else words[^1] = (words[^1].Text + text, words[^1].Start, Math.Max(end, start));
            }
        return Tidy(words, samples.Length / 16000.0);
    }

    /// <summary>Words in order, each ending no later than the next begins. Sounds Whisper describes, like [MUSIC], are not words.</summary>
    internal static ReelWord[] Tidy(IEnumerable<(string Text, double Start, double End)> heard, double seconds)
    {
        var inside = false;
        var words = new List<(string Text, double Start, double End)>();
        foreach (var w in heard)
        {
            if (w.Text.StartsWith('[') || w.Text.StartsWith('(')) inside = true;
            if (!inside && w.Text.Any(char.IsLetterOrDigit)) words.Add(w);
            else if (!inside && words.Count > 0) words[^1] = words[^1] with { Text = words[^1].Text + w.Text };
            if (w.Text.EndsWith(']') || w.Text.EndsWith(')')) inside = false;
        }
        var tidy = new ReelWord[words.Count];
        for (var i = 0; i < tidy.Length; i++)
        {
            var start = Math.Clamp(Math.Max(words[i].Start, i > 0 ? tidy[i - 1].Start + 0.04 : 0), 0, seconds);
            var next = i + 1 < tidy.Length ? Math.Max(words[i + 1].Start, start + 0.04) : seconds;
            tidy[i] = new(words[i].Text, Math.Round(start, 2), Math.Round(Math.Min(next, Math.Max(words[i].End, start + 0.12)), 2));
        }
        return tidy;
    }

    internal static float[] Loudness(float[] samples)
    {
        var sound = new float[samples.Length / 160];
        for (var i = 0; i < sound.Length; i++)
        {
            double sum = 0;
            for (var n = i * 160; n < (i + 1) * 160; n++) sum += samples[n] * samples[n];
            sound[i] = (float)Math.Round(10 * Math.Log10(sum / 160 + 1e-9), 1);
        }
        return sound;
    }

    // ---------- deciding what stays ----------

    /// <summary>The words as lines a person can read, leave out or retype: a sentence, or up to a pause.</summary>
    internal static List<ReelWord[]> Lines(ReelWord[] words)
    {
        var lines = new List<ReelWord[]>();
        for (int from = 0, i = 0; i < words.Length; i++)
            if (i + 1 == words.Length || words[i].Text[^1] is '.' or '?' or '!' || words[i + 1].Start - words[i].End > 0.8 || i - from >= 17) { lines.Add(words[from..(i + 1)]); from = i + 1; }
        return lines;
    }

    /// <summary>The parts of a clip that stay, in seconds. A pause is only cut where the sound itself is quiet, so no word loses its end.</summary>
    internal static List<(double Start, double End)> Keep(ReelClip clip, string pace, IReadOnlySet<int> drop)
    {
        var lines = Lines(clip.Words);
        var stays = new List<(double Start, double End)>();
        if (pace == "whole" || clip.Words.Length == 0) stays.Add((0, clip.Seconds));
        else
        {
            // Someone talking is well above the room they are in. Trailing sounds are not, so the line sits near the room.
            var sorted = clip.Sound.Order().ToArray();
            float room = sorted.Length > 0 ? sorted[sorted.Length / 10] : -90, voice = sorted.Length > 0 ? sorted[sorted.Length * 19 / 20] : -90, quiet = room + Math.Max(4, (voice - room) * 0.25f);
            var talk = new bool[(int)(clip.Seconds * 100) + 1];
            void Mark(double from, double to) { for (var i = Math.Max(0, (int)(from * 100)); i <= Math.Min(talk.Length - 1, (int)(to * 100)); i++) talk[i] = true; }
            foreach (var w in clip.Words) Mark(w.Start, Math.Min(w.End, w.Start + 0.12));
            // Loud parts count when they touch what is said: not a door, or the phone being put down.
            for (var i = 0; i < clip.Sound.Length; i++)
            {
                if (clip.Sound[i] <= quiet) continue;
                var from = i;
                while (i + 1 < clip.Sound.Length && clip.Sound[i + 1] > quiet) i++;
                if (clip.Words.Any(w => w.Start < i / 100.0 + 0.35 && w.End > from / 100.0 - 0.35)) Mark(from / 100.0, i / 100.0);
            }
            var pause = pace == "tight" ? 0.45 : 0.75;
            for (var i = 0; i < talk.Length; i++)
            {
                if (!talk[i]) continue;
                var from = i;
                while (i + 1 < talk.Length && talk[i + 1]) i++;
                double start = Math.Max(0, from / 100.0 - Before), end = Math.Min(clip.Seconds, i / 100.0 + After);
                if (stays.Count > 0 && start + Before - (stays[^1].End - After) <= pause) stays[^1] = (stays[^1].Start, end); else stays.Add((start, end));
            }
        }
        for (var n = 0; n < lines.Count; n++)
        {
            if (!drop.Contains(n)) continue;
            double from = n == 0 ? 0 : Quietest(clip.Sound, lines[n - 1][^1].Start + 0.08, lines[n][0].Start), to = n + 1 == lines.Count ? clip.Seconds : Quietest(clip.Sound, lines[n][^1].Start + 0.08, lines[n + 1][0].Start);
            stays = [.. stays.SelectMany(s => new[] { (s.Start, End: Math.Min(s.End, from)), (Start: Math.Max(s.Start, to), s.End) }).Where(s => s.End > s.Start)];
        }
        if (drop.Count > 0) // no scrap of silence stays behind where a line was
            stays.RemoveAll(s => !lines.Where((_, n) => !drop.Contains(n)).Any(l => l.Any(w => w.Start >= s.Start - 0.05 && w.Start < s.End)));
        return stays;
    }

    /// <summary>The best place for a cut between two words: the middle of the quietest tenth of a second.</summary>
    private static double Quietest(float[] sound, double from, double to)
    {
        int a = Math.Max(0, (int)(from * 100)), b = Math.Min(sound.Length, (int)(to * 100)) - 10, best = a;
        if (b <= a) return (from + to) / 2;
        var least = double.MaxValue;
        for (var i = a; i <= b; i++) { var sum = 0.0; for (var n = i; n < i + 10; n++) sum += sound[n]; if (sum < least) (least, best) = (sum, i); }
        return best / 100.0 + 0.05;
    }

    /// <summary>A retyped line, spread over the time the spoken one took. The same number of words keeps each word's own time.</summary>
    internal static ReelWord[] Retype(ReelWord[] line, string text)
    {
        var typed = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (typed.Length == 0) return line;
        if (typed.Length == line.Length) return [.. line.Zip(typed, (w, t) => w with { Text = t })];
        double start = line[0].Start, length = line[^1].End - start, all = typed.Sum(t => t.Length + 1), at = 0;
        return [.. typed.Select(t => { var from = start + length * at / all; at += t.Length + 1; return new ReelWord(t, from, start + length * at / all); })];
    }

    // ---------- captions ----------

    /// <summary>The captions as a subtitle file: up to four words at a time, the one being said lit up. Everything sits where no app's buttons cover it.</summary>
    internal static string Subtitles(IReadOnlyList<ReelWord> words, IReadOnlyList<double> cuts, string style, string shape, string title, double seconds)
    {
        var (width, height) = Size(shape);
        // TikTok, Reels and Shorts cover the top 250, the bottom 420 and the right 140 of a tall video.
        var (x, y, top) = shape switch { "wide" => (960, 930, 90), "square" => (540, 900, 80), _ => (500, 1390, 300) };
        var most = shape == "wide" ? 30 : 19;
        var (font, size, look) = style switch
        {
            "box" => ("Inter SemiBold", 66, "&H00FFFFFF,&H00FFFFFF,&H00201A17,&H00201A17,0,0,0,0,100,100,0,0,3,16,0"),
            "clean" => ("Inter SemiBold", 58, "&H00FFFFFF,&H00FFFFFF,&H00000000,&H78000000,0,0,0,0,100,100,0,0,1,2.5,3"),
            _ => ("Segoe UI Black", 88, "&H00FFFFFF,&H00FFFFFF,&H00000000,&H64000000,0,0,0,0,100,100,-1,0,1,7,3"),
        };
        var file = new StringBuilder($"""
            [Script Info]
            ScriptType: v4.00+
            PlayResX: {width}
            PlayResY: {height}
            WrapStyle: 0
            ScaledBorderAndShadow: yes

            [V4+ Styles]
            Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
            Style: Say,{font},{size},{look},5,60,{(shape == "tall" ? 140 : 60)},0,1
            Style: Title,Segoe UI Black,{(shape == "wide" ? 76 : 80)},&H00201A17,&H00201A17,&H00FFFFFF,&H00FFFFFF,0,0,0,0,100,100,-1,0,3,20,0,8,90,{(shape == "tall" ? 170 : 90)},{top},1

            [Events]
            Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text

            """.Replace("\r", ""));
        void Show(double from, double to, string name, string text) => file.Append(CultureInfo.InvariantCulture, $"Dialogue: 0,{Clock(from)},{Clock(to)},{name},,0,0,0,,{text}\n");
        if (title.Length > 0) Show(0, Math.Min(3.5, seconds), "Title", "{\\fad(0,180)}" + Plain(title));
        if (style == "none") return file.ToString();
        for (int from = 0, i = 0; i < words.Count; i++)
        {
            var next = i + 1 < words.Count ? words[i + 1] : null;
            var length = words.Skip(from).Take(i - from + 1).Sum(w => w.Text.Length + 1);
            var cut = next is not null && cuts.Any(c => c > words[i].Start && c <= next.Start); // a caption never rides over a cut
            if (next is not null && !cut && i - from < 3 && length + next.Text.Length <= most && words[i].Text[^1] is not ('.' or '?' or '!' or ',' or ';' or ':') && next.Start - words[i].End < 0.5) continue;
            for (var n = from; n <= i; n++)
            {
                var end = n < i ? words[n + 1].Start : Math.Min(next is null ? seconds : cut ? cuts.First(c => c > words[i].Start) : next.Start, words[i].End + 0.35);
                if (end <= words[n].Start) continue;
                var line = string.Join(' ', Enumerable.Range(from, i - from + 1).Select(k => k == n && style != "clean" ? "{\\c" + (style == "box" ? "&H00FFB45A&" : "&H0033DDFF&") + "}" + Plain(words[k].Text) + "{\\c&H00FFFFFF&}" : Plain(words[k].Text)));
                Show(words[n].Start, end, "Say", $"{{\\pos({x},{y})}}" + line);
            }
            from = i + 1;
        }
        return file.ToString();
    }

    private static string Plain(string text) => Regex.Replace(text, @"\s+", " ").Replace('{', '(').Replace('}', ')').Replace('\\', '/').Trim(); // these would be read as commands
    private static string Clock(double seconds) { var t = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, seconds) * 100) * 10); return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}"); }

    // ---------- making it ----------

    internal static async Task<(string File, string Maker)> MakeAsync(FactoryReel reel, string shape, byte[] font, string folder, Action<string> say, CancellationToken ct)
    {
        if (!Ready) throw new InvalidOperationException(Missing);
        if (reel.Clips.Length == 0 || reel.Clips.Any(c => !File.Exists(c))) throw new InvalidOperationException("The footage for this reel is gone. Add it again.");
        var work = Directory.CreateDirectory(Path.Combine(folder, "reel-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(work, "Inter-SemiBold.ttf"), font, ct);
            var clips = new List<ReelClip>();
            for (var n = 0; n < reel.Clips.Length; n++) clips.Add(await ListenAsync(reel.Clips[n], step => say(reel.Clips.Length > 1 ? $"{step}, clip {n + 1} of {reel.Clips.Length}" : step), ct));
            var fps = clips.Max(c => c.Fps) is var fastest && fastest < 24.5 ? 24 : fastest < 25.5 ? 25 : 30;
            var plans = new List<(string Clip, ReelClip Facts, List<(int From, int To)> Frames, List<ReelWord> Words, bool Title)>();
            var number = 0;
            foreach (var (path, clip) in reel.Clips.Zip(clips))
            {
                var lines = Lines(clip.Words);
                var gone = (reel.Drop ?? []).Select(d => d - number).ToHashSet();
                // Whole frames, so picture and sound are cut at the same instant and never drift apart.
                var frames = Keep(clip, reel.Pace, gone).Select(s => (From: (int)Math.Round(s.Start * fps), To: (int)Math.Round(s.End * fps))).Where(f => f.To > f.From).ToList();
                var words = lines.Select((line, n) => (line, n)).Where(l => !gone.Contains(l.n)).SelectMany(l => reel.Fix?.GetValueOrDefault(number + l.n) is { } typed ? Retype(l.line, typed) : l.line).ToList();
                number += lines.Count;
                if (frames.Count > 0) plans.Add((path, clip, frames, words, plans.Count == 0));
            }
            if (plans.Count == 0) throw new InvalidOperationException("Every line is left out, so there is nothing to show. Put one back.");
            int total = plans.Sum(p => p.Frames.Sum(f => f.To - f.From)), before = 0;
            var (width, height) = Size(shape);
            for (var n = 0; n < plans.Count; n++)
            {
                var (path, clip, frames, words, first) = plans[n];
                var length = frames.Sum(f => f.To - f.From);
                double? Moved(double at) { var done = 0; foreach (var (from, to) in frames) { if (at * fps < to) return at * fps >= from - 1 ? (done + Math.Max(0, at * fps - from)) / fps : null; done += to - from; } return null; }
                var moved = words.Select(w => Moved(w.Start) is { } start ? new ReelWord(w.Text, start, Math.Max(start + 0.05, Moved(w.End) ?? start + 0.3)) : null).OfType<ReelWord>().ToList();
                var cuts = new List<double>(); for (int i = 0, at = 0; i < frames.Count - 1; i++) cuts.Add((double)(at += frames[i].To - frames[i].From) / fps);
                await File.WriteAllTextAsync(Path.Combine(work, $"{n}.ass"), Subtitles(moved, cuts, reel.Captions, shape, first ? reel.Title : "", (double)length / fps), ct);
                var pick = "select='" + string.Join('+', frames.Select(f => $"between(n,{f.From},{f.To - 1})")) + "'";
                var fit = reel.Frame == "whole"
                    ? $"split[a][b];[a]scale={width / 4}:{height / 4}:force_original_aspect_ratio=increase,crop={width / 4}:{height / 4},gblur=14,eq=brightness=-0.12,scale={width}:{height}[back];[b]scale={width}:{height}:force_original_aspect_ratio=decrease:flags=lanczos[front];[back][front]overlay=(W-w)/2:(H-h)/2"
                    : $"scale={width}:{height}:force_original_aspect_ratio=increase:flags=lanczos,crop={width}:{height}";
                var ends = Num((double)frames[^1].To / fps); // sound can run out before the picture, and padding with no end never finishes
                var sound = clip.HasSound ? "[0:a:0]aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo" : $"anullsrc=r=48000:cl=stereo:d={ends}";
                await File.WriteAllTextAsync(Path.Combine(work, $"{n}.graph"), // a file, as a long talk has more cuts than a command line holds
                    $"[0:v:0]fps={fps}:start_time=0,{pick},setpts=N/({fps}*TB){Colour(clip)},{fit},setsar=1,format=yuv420p,ass={n}.ass:fontsdir=.[v];{sound},apad=whole_dur={ends},asetnsamples=n={48000 / fps}:p=0,a{pick},asetpts=N/SR/TB,atrim=end={Num((double)length / fps)}[a]", ct);
                var done = before;
                await FfmpegAsync(work, ["-i", path, "-filter_complex_script", $"{n}.graph", "-map", "[v]", "-map", "[a]", "-frames:v", $"{length}", "-r", $"{fps}", "-c:v", "libx264", "-preset", "fast", "-crf", "18", "-video_track_timescale", "90000",
                    "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709", "-c:a", "pcm_s16le", "-map_metadata", "-1", /* a phone writes where it was filmed */ "-progress", "pipe:1", $"{n}.mov"],
                    line => { if (Frame().Match(line) is { Success: true } m) say($"Cutting and captioning, {Math.Min(100, 100 * (done + int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) / total)}%"); }, "this reel", ct);
                before += length;
            }
            say("Levelling the sound");
            await File.WriteAllLinesAsync(Path.Combine(work, "all.txt"), plans.Select((_, n) => $"file '{n}.mov'"), ct);
            var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".mp4");
            string[] level = plans.Any(p => p.Facts.HasSound) ? ["-af", "loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000"] : [];
            await FfmpegAsync(work, ["-f", "concat", "-i", "all.txt", "-c:v", "copy", .. level, "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", file], _ => { }, "the finished reel", ct);
            return (file, "Cut on this PC");
        }
        finally { try { Directory.Delete(work, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>Phones film in HDR. iPhone's kind (HLG) is made to be read as ordinary video too, and reading it that way keeps skin natural: a full conversion turned faces red. The other kind (PQ) comes out gray without one.</summary>
    private static string Colour(ReelClip clip) => clip.Transfer switch
    {
        "arib-std-b67" => ",scale=out_color_matrix=bt709:out_range=tv,setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709,eq=contrast=1.07:saturation=1.12",
        "smpte2084" => ",zscale=t=linear:npl=203,format=gbrpf32le,zscale=p=bt709,tonemap=hable:desat=2,zscale=t=bt709:m=bt709:r=tv,format=yuv420p",
        _ => "",
    };
    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    [GeneratedRegex(@"^frame=\s*(\d+)")] private static partial Regex Frame();

    private static async Task FfmpegAsync(string folder, string[] args, Action<string> line, string what, CancellationToken ct)
    {
        var last = "";
        var (code, _) = await LightEngine.StartAsync(ToolPath.Find("ffmpeg") ?? throw new InvalidOperationException(Missing), ["-nostdin", "-y", "-v", "error", "-protocol_whitelist", "file,pipe,crypto,data", .. args], text => { if (!text.Contains('=')) last = text; line(text); }, ct, folder);
        if (code != 0) throw new InvalidOperationException($"FFmpeg could not make {what}." + (last.Length > 0 ? " It said: " + last : ""));
    }
}
