using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.Ggml;

namespace AgentDeck;

// Push-to-talk: hold the mic to record, release to transcribe on this PC with Whisper (no cloud, no key).
// A quick click still opens Windows voice typing (Win+H).
public partial class MainWindow
{
    private WaveInEvent? mic;
    private MemoryStream? heard;
    private readonly Stopwatch held = new();

    internal static string VoiceModel => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDeck", "ggml-base.en.bin");

    private void MicDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (mic is not null) return;
        held.Restart();
        try
        {
            heard = new MemoryStream();
            mic = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1) };
            mic.DataAvailable += (_, a) => heard?.Write(a.Buffer, 0, a.BytesRecorded);
            mic.StartRecording();
            ((UIElement)sender).CaptureMouse();
            ComposerStatus.Text = "Listening… release to transcribe";
        }
        catch (NAudio.MmException) { mic = null; ComposerStatus.Text = "No microphone found."; }
    }

    private async void MicUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ((UIElement)sender).ReleaseMouseCapture();
        if (mic is null) return;
        mic.StopRecording();
        mic.Dispose();
        mic = null;
        var audio = heard!.ToArray();
        heard = null;
        if (held.ElapsedMilliseconds < 400)
        {
            ComposerStatus.Text = "";
            Dictate(sender, e);
            return;
        }
        try
        {
            if (!File.Exists(VoiceModel))
            {
                ComposerStatus.Text = "Downloading the voice model once (about 140 MB)…";
                Directory.CreateDirectory(Path.GetDirectoryName(VoiceModel)!);
                var part = VoiceModel + ".part";
                await using (var model = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.BaseEn))
                await using (var file = File.Create(part))
                    await model.CopyToAsync(file);
                File.Move(part, VoiceModel, true);
            }
            ComposerStatus.Text = "Transcribing…";
            var text = await Task.Run(() => Transcribe(audio));
            if (text.Length > 0)
            {
                Prompt.Text = Prompt.Text.Length == 0 ? text : Prompt.Text.TrimEnd() + " " + text;
                Prompt.CaretIndex = Prompt.Text.Length;
                Prompt.Focus();
            }
            ComposerStatus.Text = text.Length == 0 ? "Didn't catch that." : "";
        }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or WhisperModelLoadException or WhisperProcessingException or InvalidOperationException)
        {
            ComposerStatus.Text = "Voice: " + ShortError(ex);
        }
    }

    internal static async Task<string> Transcribe(byte[] pcm16)
    {
        var samples = new float[pcm16.Length / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(pcm16, i * 2) / 32768f;
        using var factory = WhisperFactory.FromPath(VoiceModel);
        using var processor = factory.CreateBuilder().WithLanguage("en").Build();
        var text = new System.Text.StringBuilder();
        await foreach (var segment in processor.ProcessAsync(samples))
            text.Append(segment.Text);
        return text.ToString().Trim();
    }
}
