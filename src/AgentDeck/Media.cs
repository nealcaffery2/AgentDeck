using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgentDeck;

internal static class Media
{
    private const int MaximumBytes = 12 * 1024 * 1024;
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tiff", ".tif" };

    public static bool VideoType(string extension) => extension.ToLowerInvariant() is ".mp4" or ".mov" or ".m4v" or ".webm" or ".mkv" or ".avi" or ".wmv";

    public static async Task<BitmapSource?> ThumbnailAsync(Attachment attachment)
    {
        try
        {
            return await Task.Run(async () =>
            {
                using var buffer = new MemoryStream();
                if (attachment.IsVideo)
                {
                    var exe = ToolPath.Find("ffmpeg");
                    if (exe is null) return null;
                    var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    foreach (var arg in new[] { "-nostdin", "-v", "error", "-protocol_whitelist", "file,pipe", "-i", attachment.Path, "-frames:v", "1", "-vf", "scale=480:270:force_original_aspect_ratio=decrease", "-f", "image2pipe", "-c:v", "mjpeg", "pipe:1" }) start.ArgumentList.Add(arg);
                    using var process = Process.Start(start)!;
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var error = process.StandardError.ReadToEndAsync(timeout.Token);
                    try
                    {
                        await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(buffer, timeout.Token), process.WaitForExitAsync(timeout.Token), error);
                        if (process.ExitCode != 0) return null;
                    }
                    finally { if (!process.HasExited) process.Kill(true); }
                }
                else if (attachment.IsImage)
                {
                    using var file = File.OpenRead(attachment.Path);
                    await file.CopyToAsync(buffer);
                }
                else return null;
                buffer.Position = 0;
                var image = new BitmapImage();
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 480; image.StreamSource = buffer; image.EndInit(); image.Freeze();
                return (BitmapSource)image;
            });
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException or FormatException) { return null; }
    }

    public static Attachment Import(string path, string data)
    {
        var file = new FileInfo(path);
        var maximum = VideoType(file.Extension) ? 200 * 1024 * 1024 : MaximumBytes;
        if (file.Length > maximum)
            throw new InvalidOperationException($"{file.Name} exceeds the {maximum / 1024 / 1024} MB attachment limit.");
        var width = 0;
        var height = 0;
        if (ImageTypes.Contains(file.Extension))
        {
            using var input = file.OpenRead();
            var frame = BitmapDecoder.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            width = frame.PixelWidth;
            height = frame.PixelHeight;
            if ((long)width * height > 30_000_000)
                throw new InvalidOperationException($"{file.Name} exceeds the 30 megapixel preview limit.");
        }
        var target = NewPath(data, file.Extension);
        File.Copy(file.FullName, target);
        return new Attachment(file.Name, target, file.Length, width, height);
    }

    public static Attachment ImportClipboard(BitmapSource image, string data)
    {
        if ((long)image.PixelWidth * image.PixelHeight > 30_000_000)
            throw new InvalidOperationException("Clipboard image exceeds the 30 megapixel preview limit.");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        if (buffer.Length > MaximumBytes)
            throw new InvalidOperationException("Clipboard image exceeds the 12 MB attachment limit.");
        var target = NewPath(data, ".png");
        File.WriteAllBytes(target, buffer.ToArray());
        return new Attachment($"Screenshot {DateTime.Now:HH-mm-ss}.png", target, buffer.Length, image.PixelWidth, image.PixelHeight);
    }

    private static string NewPath(string data, string extension)
    {
        var folder = Path.Combine(data, "attachments");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, Guid.NewGuid().ToString("N") + extension);
    }

    public static void Preview(Window owner, Attachment[] attachments)
    {
        var window = new Window { Owner = MainWindow.LiveOwner(owner), Title = attachments.Length == 1 ? "Image preview" : "Compare images",
            Width = 970, Height = 660, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var grid = new Grid { Margin = new Thickness(12) };
        foreach (var attachment in attachments)
        {
            var index = grid.ColumnDefinitions.Count;
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var panel = new DockPanel { Margin = new Thickness(5) };
            var toolbar = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(toolbar, Dock.Top);
            panel.Children.Add(toolbar);
            toolbar.Children.Add(new TextBlock { Text = $"{attachment.Name}  ·  {attachment.Detail}", Margin = new Thickness(0, 8, 8, 0), MaxWidth = 270, TextTrimming = TextTrimming.CharacterEllipsis });
            var shown = attachment.Width > 0 ? Math.Min(attachment.Width, 520) : 520;
            var image = new Image { Stretch = Stretch.Uniform, Width = shown };
            var animated = Path.GetExtension(attachment.Path).Equals(".gif", StringComparison.OrdinalIgnoreCase);
            var decoded = 0; // pixel width decoded so far; 0 while loading, int.MaxValue once full size
            var closed = false;
            window.Closed += (_, _) => closed = true;
            // The Image has no height until a picture arrives, so a failure needs its own visible line, not a tooltip.
            var unavailable = new TextBlock { Text = "Preview unavailable", Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
            DockPanel.SetDock(unavailable, Dock.Top);
            panel.Children.Add(unavailable);
            if (!File.Exists(attachment.Path)) throw new FileNotFoundException($"{attachment.Name} is no longer on this PC.", attachment.Path);
            // Called after a decode and after each zoom: a zoom made while the first decode was still running is honored once it lands.
            void FullIfZoomed()
            {
                if (decoded <= 0 || decoded == int.MaxValue || image.Width <= decoded / 2.0) return;
                decoded = int.MaxValue; // one full decode, not one per click
                _ = Task.Run(() => Decode(attachment.Path, 0)).ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion && !closed) image.Source = t.Result; else _ = t.Exception; }, TaskScheduler.FromCurrentSynchronizationContext());
            }
            // async void: every exception is caught here, since one escaping would end the app.
            async void Load(int width)
            {
                try
                {
                    if (animated)
                    {
                        // A GIF needs every frame for playback, so it is decoded whole, on a worker like photos: a large one froze the window.
                        var (frames, delays) = await Task.Run(() => DecodeGif(attachment.Path));
                        if (closed) return;
                        image.Source = frames[0];
                        decoded = int.MaxValue;
                        if (frames.Length < 2) return;
                        var position = 0;
                        var timer = new DispatcherTimer { Interval = delays[0] };
                        timer.Tick += (_, _) => { position = (position + 1) % frames.Length; image.Source = frames[position]; timer.Interval = delays[position]; };
                        timer.Start();
                        window.Closed += (_, _) => timer.Stop();
                        return;
                    }
                    var picture = await Task.Run(() => Decode(attachment.Path, width));
                    if (closed) return;
                    image.Source = picture;
                    decoded = width == 0 ? int.MaxValue : width;
                    FullIfZoomed();
                }
                catch (Exception ex)
                {
                    App.LogError(ex);
                    if (image.Source is null) unavailable.Visibility = Visibility.Visible;
                }
            }
            // A full-size photo decoded on the UI thread froze the window. Decode about 2x the shown width on a worker, and decode
            // full size only when zoom asks for more pixels than that.
            Load(animated || attachment.Width > 0 && attachment.Width <= shown * 2 ? 0 : (int)shown * 2);
            var scroller = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = image, PanningMode = PanningMode.Both };
            Point? drag = null;
            scroller.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.Source != image) return;
                drag = e.GetPosition(scroller);
                scroller.CaptureMouse();
            };
            scroller.PreviewMouseMove += (_, e) =>
            {
                if (drag is not Point prior || e.LeftButton != MouseButtonState.Pressed) return;
                var next = e.GetPosition(scroller);
                scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset + prior.X - next.X);
                scroller.ScrollToVerticalOffset(scroller.VerticalOffset + prior.Y - next.Y);
                drag = next;
            };
            scroller.PreviewMouseLeftButtonUp += (_, _) => { drag = null; scroller.ReleaseMouseCapture(); };
            foreach (var (label, factor) in new[] { ("−", 0.8), ("+", 1.25) })
            {
                var button = new Button { Content = label, Padding = new Thickness(7, 2, 7, 2) };
                button.Click += (_, _) =>
                {
                    image.Width = Math.Clamp(image.Width * factor, 40, 16000);
                    FullIfZoomed();
                };
                toolbar.Children.Add(button);
            }
            panel.Children.Add(scroller);
            Grid.SetColumn(panel, index);
            grid.Children.Add(panel);
        }
        window.Content = grid;
        window.Show();
    }

    // Frames are frozen and their delays read here, on the worker, so the UI thread only swaps finished pictures.
    private static (BitmapSource[] Frames, TimeSpan[] Delays) DecodeGif(string path)
    {
        using var input = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frames = new BitmapSource[decoder.Frames.Count];
        var delays = new TimeSpan[frames.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            var frame = decoder.Frames[i];
            delays[i] = TimeSpan.FromMilliseconds(frame.Metadata is BitmapMetadata meta && meta.GetQuery("/grctlext/Delay") is ushort delay ? Math.Max(20, delay * 10) : 100);
            frame.Freeze();
            frames[i] = frame;
        }
        if (frames.Length == 0) throw new FileFormatException("The GIF has no frames.");
        return (frames, delays);
    }

    // OnLoad reads the file once and closes it, so a screenshot or generated image is never left locked; frozen to cross threads.
    private static BitmapSource Decode(string path, int width)
    {
        var bytes = File.ReadAllBytes(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (width > 0) image.DecodePixelWidth = width;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static void PreviewVideo(Window owner, Attachment attachment)
    {
        var window = new Window { Owner = MainWindow.LiveOwner(owner), Title = attachment.Name, Width = 960, Height = 640, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var player = new MediaElement { Source = new Uri(attachment.Path), Volume = 0, LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform, ScrubbingEnabled = true };
        var body = new DockPanel { Margin = new Thickness(16) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var play = new Button { Content = "Play / pause" }; var restart = new Button { Content = "Restart" };
        var status = new TextBlock { Text = "Local video preview", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var playing = false;
        play.Click += (_, _) => { if (playing) player.Pause(); else { player.Volume = 1; player.Play(); } playing = !playing; };
        restart.Click += (_, _) => { player.Position = TimeSpan.Zero; player.Volume = 1; player.Play(); playing = true; };
        player.MediaOpened += (_, _) => { player.Pause(); playing = false; };
        player.MediaEnded += (_, _) => { player.Pause(); playing = false; };
        player.MediaFailed += (_, _) => status.Text = "This video codec cannot play here. Open the original file in your video player.";
        controls.Children.Add(play); controls.Children.Add(restart); controls.Children.Add(status);
        DockPanel.SetDock(controls, Dock.Bottom); body.Children.Add(controls); body.Children.Add(player);
        window.Content = body; window.Closed += (_, _) => player.Close(); window.Show(); player.Play();
    }
}
