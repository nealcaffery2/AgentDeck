using AgentDeck;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class FeatureChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(string folder)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var dispatcher = Dispatcher.CurrentDispatcher;
        var task = RunAsync(folder);
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
        SynchronizationContext.SetSynchronizationContext(previous);
        task.GetAwaiter().GetResult();
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
    private static async Task Git(string root, params string[] args)
    {
        using var cli = new ProviderProcess("git", root, args);
        await cli.ReadAllAsync(CancellationToken.None);
        if (await cli.ExitAsync(CancellationToken.None) != 0) throw await cli.FailureAsync("fixture git", CancellationToken.None);
    }
    private static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }
    private static void Capture(MainWindow window, string name)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1440, 900)); root.Arrange(new Rect(0, 0, 1440, 900)); root.UpdateLayout();
        if (Environment.GetEnvironmentVariable("AGENTDECK_AUDIT_IMAGES") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var bitmap = new RenderTargetBitmap(1440, 900, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen()) dc.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, new Rect(0, 0, 1440, 900));
        bitmap.Render(background); bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png")); encoder.Save(file);
    }
    private static async Task RunAsync(string folder)
    {
        await GeneralWorkspaceChecks.UiAsync(folder);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var repo = Path.Combine(folder, "review-repo"); Directory.CreateDirectory(repo);
        await Git(repo, "init", "-b", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "notes.md"), "keep\nold\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "before old name.txt"), "same\n");
        await Git(repo, "add", ".");
        await Git(repo, "-c", "user.name=Smoke", "-c", "user.email=smoke@example.invalid", "-c", "commit.gpgSign=false", "commit", "-m", "fixture");
        await Git(repo, "switch", "-c", "review");
        await File.WriteAllTextAsync(Path.Combine(repo, "notes.md"), "keep\nnew\nextra\n");
        await Git(repo, "add", "notes.md");
        await File.AppendAllTextAsync(Path.Combine(repo, "notes.md"), "later\n");
        await Git(repo, "mv", "before old name.txt", "after new name.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "new space ü.md"), "fresh\n");
        await File.WriteAllBytesAsync(Path.Combine(repo, "image.bin"), [0, 1, 2]);
        var snapshot = await GitChanges.ReadAsync(repo, false, timeout.Token);
        var notes = snapshot.Files.Single(f => f.Path == "notes.md");
        Check(notes.Added == 3 && notes.Removed == 1, "Changes counts combine staged and unstaged edits against HEAD");
        Check(snapshot.Files.Single(f => f.Path == "after new name.txt").Previous == "before old name.txt", "NUL-delimited status preserves renamed paths containing spaces");
        Check(snapshot.Files.Single(f => f.Path == "new space ü.md").Added == 1 && snapshot.Files.Single(f => f.Path == "image.bin").Binary, "Untracked Unicode filenames and binary files appear with accurate metadata");
        var patch = await GitChanges.DiffAsync(snapshot, notes, timeout.Token);
        Check(patch.Contains("-old") && patch.Contains("+new") && patch.Contains("+later"), "Selecting a tracked file produces its combined real diff");
        await Git(repo, "branch", "--set-upstream-to", "main");
        var branch = await GitChanges.ReadAsync(repo, true, timeout.Token);
        Check(branch.Upstream == "main" && branch.Files.Any(f => f.Path == "notes.md"), "Branch comparison resolves the configured upstream and merge base");
        var unborn = Path.Combine(folder, "unborn-repo"); Directory.CreateDirectory(unborn); await Git(unborn, "init", "-b", "main");
        await File.WriteAllTextAsync(Path.Combine(unborn, "first.txt"), "first\n");
        Check((await GitChanges.ReadAsync(unborn, false, timeout.Token)).Files.Single().Added == 1, "Changes works before the repository has its first commit");

        using var store = new DeckStore(Path.Combine(folder, "feature-views.db"));
        store.Save("settings", new Settings(SetupComplete: true, CodexPaused: true, ClaudePaused: true, LocalPaused: true, AutoSkills: false));
        store.Save("projects", new List<Project> { new("general", "Review workspace", repo, "General") });
        var window = new MainWindow(store, folder);
        window.ShowTool("Changes", false); await window.LoadChanges();
        var filter = (TextBox)typeof(MainWindow).GetField("changeFilter", Flags)!.GetValue(window)!;
        var list = (ListBox)typeof(MainWindow).GetField("changeList", Flags)!.GetValue(window)!;
        filter.Text = "notes.md";
        await (Task)typeof(MainWindow).GetMethod("ShowSelectedDiff", Flags)!.Invoke(window, null)!;
        var diff = (RichTextBox)typeof(MainWindow).GetField("changeView", Flags)!.GetValue(window)!;
        Check(list.Items.Count == 1 && new TextRange(diff.Document.ContentStart, diff.Document.ContentEnd).Text.Contains("+later") && diff.Document.Blocks.OfType<Paragraph>().Any(p => p.Background is not null),
            "Changes filter and file selection render real added/removed lines with colored backgrounds");
        filter.Text = "";
        typeof(MainWindow).GetMethod("ToggleChangesExpanded", Flags)!.Invoke(window, null);
        Capture(window, "changes-expanded");
        Check(((Border)window.FindName("ChangesOverlay")).Visibility == Visibility.Visible, "Changes expands into the full review workspace");
        typeof(MainWindow).GetMethod("ToggleChangesExpanded", Flags)!.Invoke(window, null);
        Check(((Border)window.FindName("ChangesOverlay")).Child is null, "Returning to chat restores the same Changes control");
        window.ShowTool("Activity", false);
        ((StackPanel)window.FindName("Conversation")).Children.Clear();
        var rawPlan = JsonSerializer.Serialize(new { tasks = new[] { new { id = "research", title = "Review the strongest video ideas", objective = "Compare the hook, audience questions and evidence in each example. Return a useful shortlist with sources.", acceptance = "Each idea includes a source, a clear angle and a reason it fits the audience.", dependsOn = Array.Empty<string>() } } });
        var planned = (TextBox)typeof(MainWindow).GetMethod("RenderEntry", Flags)!.Invoke(window, [new Entry("Codex · Codex · Worktree plan", rawPlan, [])])!;
        Check(((Panel)planned.Parent).Children.OfType<FrameworkElement>().Any(x => x.Tag as string == "work-plan") && planned.Text.Length == 0,
            "Structured task plans render task cards with completion criteria instead of a raw JSON bubble");
        Check(MainWindow.ReadPlan("{\"tasks\":[{\"title\":\"bad\"}]}") is null && MainWindow.ReadPlan("{\"other\":1}") is null && MainWindow.DisplayAuthor("Codex · Codex · Worktree plan") == "Codex · Worktree plan", "Malformed task JSON falls back safely and duplicate provider labels are removed");
        Capture(window, "plan-card");

        var png = Path.Combine(folder, "preview-fixture.png");
        var pixels = Enumerable.Range(0, 320 * 180).SelectMany(i => new byte[] { (byte)(i % 255), 140, 20, 255 }).ToArray();
        var image = BitmapSource.Create(320, 180, 96, 96, PixelFormats.Bgra32, null, pixels, 320 * 4);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using (var file = File.Create(png)) encoder.Save(file);
        var attachment = Media.Import(png, folder);
        var thumb = await Media.ThumbnailAsync(attachment);
        Check(thumb is { IsFrozen: true, PixelWidth: <= 480 }, "Image preview is a real, bounded thumbnail that can be reused across UI threads");
        using (File.Open(attachment.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Check(await Media.ThumbnailAsync(new("missing.png", Path.Combine(folder, "missing.png"), 0, 10, 10)) is null, "Missing attachment previews fail without crashing the conversation");
        var drafts = (List<Attachment>)typeof(MainWindow).GetField("draft", Flags)!.GetValue(window)!;
        drafts.Add(attachment);
        if (ToolPath.Find("ffmpeg") is not null)
        {
            var clip = Path.Combine(folder, "preview-fixture.mp4");
            using var cli = new ProviderProcess("ffmpeg", folder, ["-nostdin", "-v", "error", "-f", "lavfi", "-i", "color=c=0x00AACC:s=160x90:d=0.3", "-c:v", "libx264", "-pix_fmt", "yuv420p", clip]);
            await cli.ReadAllAsync(timeout.Token);
            if (await cli.ExitAsync(timeout.Token) != 0) throw await cli.FailureAsync("video fixture", timeout.Token);
            var video = Media.Import(clip, folder); var frame = await Media.ThumbnailAsync(video);
            Check(video.IsVideo && !video.IsImage && frame is not null && video.Detail.Contains("preview only"), "Video attachment shows a decoded real frame and is clearly labeled as a local preview");
            drafts.Add(video);
            var context = (string)typeof(MainWindow).GetMethod("BuildContext", Flags)!.Invoke(window, ["What is attached?", new List<Attachment> { video }])!;
            Check(context.Contains("video content has not been sent"), "Video previews do not pass binary data to a text model or block chat submission");
            if (Environment.GetEnvironmentVariable("AGENTDECK_LIVE_VIDEO") is not null)
            {
                var owner = new Window { Title = "AgentDeck media check", Width = 300, Height = 150 };
                owner.Show();
                Media.PreviewVideo(owner, video);
                var previewWindow = Application.Current.Windows.Cast<Window>().Single(w => w.Title == video.Name);
                try
                {
                    var player = Children(previewWindow).OfType<MediaElement>().Single();
                    var until = DateTime.UtcNow.AddSeconds(8);
                    while (player.NaturalVideoWidth == 0 && DateTime.UtcNow < until) await Task.Delay(50);
                    Check(player.NaturalVideoWidth == 160 && player.NaturalVideoHeight == 90, "LIVE: native video preview opens and decodes the MP4 fixture");
                    var play = Children(previewWindow).OfType<Button>().Single(b => b.Content as string == "Play / pause");
                    play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(player.Volume == 1, "LIVE: preview play control enables playback on demand");
                }
                finally { previewWindow.Close(); owner.Close(); }
            }
        }
        typeof(MainWindow).GetMethod("RefreshDraft", Flags)!.Invoke(window, null);
        var strip = (WrapPanel)window.FindName("DraftAttachments");
        var previewImages = new List<Image>();
        foreach (var button in strip.Children.OfType<Grid>().Select(g => g.Children.OfType<Button>().First()))
        {
            previewImages.Add(((StackPanel)button.Content).Children.OfType<Grid>().Single().Children.OfType<Image>().Single());
            button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        }
        var waitUntil = DateTime.UtcNow.AddSeconds(12);
        while (previewImages.Any(i => i.Source is null) && DateTime.UtcNow < waitUntil) await Task.Delay(30);
        Check(previewImages.Count > 0 && previewImages.All(i => i.Source is not null), "Draft attachment controls load visible image and video thumbnails asynchronously");
        Capture(window, "attachment-previews");
        window.Close();
    }
}
