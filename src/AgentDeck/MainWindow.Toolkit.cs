using System.IO;
using System.Text.Json;
using NAudio.Wave;

namespace AgentDeck;

// Tools AgentDeck runs itself for any model: spoken audio out (Windows voice) and audio/video in (local Whisper transcript).
public partial class MainWindow
{
    private readonly Dictionary<string, string> transcripts = [];

    internal static bool AudioType(string extension) => extension.ToLowerInvariant() is ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".ogg";

    private string SpeakToFile(string text)
    {
        text = text.Trim();
        if (text.Length is < 1 or > 20000) return "Error: speech text must be 1 to 20,000 characters.";
        var folder = Path.Combine(data, "media"); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "speech-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".wav");
        using (var voice = new System.Speech.Synthesis.SpeechSynthesizer()) { voice.SetOutputToWaveFile(path); voice.Speak(text); }
        AgentActivity.Report(ActivityKind.File, "Saved voice audio " + Path.GetFileName(path));
        return JsonSerializer.Serialize(new { path });
    }

    /// <summary>Transcribes dropped audio and video locally so every model, even text-only ones, can work with what was said.</summary>
    internal async Task TranscribeAttachments(IEnumerable<Attachment> attachments, CancellationToken ct)
    {
        foreach (var media in attachments.Where(a => (a.IsVideo || AudioType(Path.GetExtension(a.Name))) && !transcripts.ContainsKey(a.Path)))
        {
            if (!File.Exists(VoiceModel)) { transcripts[media.Path] = "(not transcribed: turn on voice typing once so AgentDeck downloads its speech model)"; continue; }
            ComposerStatus.Text = $"Transcribing {media.Name} on this PC…";
            transcripts[media.Path] = await Task.Run(async () =>
            {
                using var reader = new MediaFoundationReader(media.Path);
                if (reader.TotalTime > TimeSpan.FromMinutes(90)) return "(not transcribed: longer than 90 minutes)";
                using var resampler = new MediaFoundationResampler(reader, new WaveFormat(16000, 16, 1));
                using var pcm = new MemoryStream(); var buffer = new byte[65536]; int read;
                while ((read = resampler.Read(buffer, 0, buffer.Length)) > 0) { ct.ThrowIfCancellationRequested(); pcm.Write(buffer, 0, read); }
                var text = await Transcribe(pcm.ToArray());
                return text.Length > 0 ? text : "(no speech found)";
            }, ct);
        }
    }
}
