using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

/// <summary>Someone saved once and put in any shot: the words that describe them and the picture new shots start from.</summary>
internal sealed record FactoryCharacter(string Id, string Name, string Look, string? Picture);

/// <summary>One picture or clip to make, and what came of it. State: waiting, working, done, failed or stopped. Shape: tall, wide or square.
/// Engine: auto, light, comfy, "comfy|" and a model, "vast|" and a model (a rented GPU), or kling (paid). Closeness is how far a picture may move from its start picture, 0 to 1.</summary>
internal sealed record FactoryItem(string Id, string Kind, string Prompt, string Shape, int Seconds, string Engine, DateTimeOffset At, string State = "waiting", string? Note = null, string? File = null,
    string? Character = null, string? From = null, double Closeness = 0.6, long Seed = 0, bool Keep = false, DateTimeOffset? After = null, DateTimeOffset? Started = null, int Took = 0, string? Maker = null, string? Cost = null,
    string? Look = null, string? Camera = null, string? Light = null, FactoryReel? Reel = null)
{
    public bool Paid => Engine == "kling";
    /// <summary>Made on a rented GPU. It may start over after a restart: the limit agreed for the list still holds.</summary>
    public bool Rented => Engine.StartsWith("vast|", StringComparison.Ordinal);
}

/// <summary>Makes one item and returns its file and what made it.</summary>
internal delegate Task<(string File, string Maker)> FactoryMaker(FactoryItem item, FactoryCharacter? who, Action<string> say, CancellationToken ct);

/// <summary>Content Factory's queue, gallery and saved characters. One render at a time, as a card holds one model. It survives a restart.
/// Everything here runs on the window's thread; only the maker's own work leaves it.</summary>
internal sealed class ContentFactory
{
    internal const int MaxShots = 200;
    private readonly DeckStore store;
    private readonly FactoryMaker make;
    private readonly List<FactoryItem> items;
    private readonly List<FactoryCharacter> characters;
    private CancellationTokenSource? stop;
    private bool running, closed;

    internal string Folder { get; }
    internal string Step { get; private set; } = "";
    internal bool Paused { get; private set; }
    internal IReadOnlyList<FactoryItem> Items => items;
    internal IReadOnlyList<FactoryCharacter> Characters => characters;

    internal ContentFactory(DeckStore store, string folder, FactoryMaker make)
    {
        (this.store, Folder, this.make) = (store, folder, make);
        characters = store.Load("factory-characters", new List<FactoryCharacter>());
        Paused = store.Load("factory-paused", false);
        // A render cut off by a restart starts over. A paid one does not: it may already be charged.
        items = store.Load("factory-items", new List<FactoryItem>()).ConvertAll(i => i.State != "working" ? i
            : i.Paid ? i with { State = "failed", Note = "AgentDeck closed while this was being made. Check your Higgsfield account before you make it again, as it may already be paid for." }
            : i with { State = "waiting", Started = null });
        SweepFootage();
    }

    internal FactoryItem? Find(string? id) => items.FirstOrDefault(i => i.Id == id);
    internal FactoryCharacter? Who(string? id) => characters.FirstOrDefault(c => c.Id == id);

    internal void Add(IEnumerable<FactoryItem> added)
    {
        items.AddRange(added);
        Save();
        _ = RunAsync();
    }

    /// <summary>Works through what is due, oldest first. Called when something is added or resumed, and on a timer for shots set for later.</summary>
    internal async Task RunAsync()
    {
        if (running) return;
        running = true;
        try
        {
            while (!Paused && items.FirstOrDefault(i => i.State == "waiting" && !(i.After > DateTimeOffset.Now)) is { } next)
            {
                StayAwake(true);
                await MakeAsync(next.Id);
            }
        }
        finally { running = false; StayAwake(false); }
    }

    private async Task MakeAsync(string id)
    {
        using var cancel = stop = new CancellationTokenSource();
        Step = "Starting";
        var started = DateTimeOffset.Now;
        var item = Change(id, i => i with { State = "working", Started = started, Note = null, Seed = i.Seed > 0 ? i.Seed : Random.Shared.NextInt64(1, 1L << 31) });
        string state = "failed", note = ""; string? file = null, maker = null;
        try
        {
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Folder))!).AvailableFreeSpace < 1L << 30) throw new InvalidOperationException("Less than 1 GB is free on this PC's drive. Free some space, then make it again.");
            (file, maker) = await make(item, Who(item.Character), step => Step = step, cancel.Token);
            state = "done";
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { state = "stopped"; }
        catch (Exception ex) { note = TextSafety.Clean(ex.Message); } // one bad shot must not end the night's list
        finally { stop = null; Step = ""; }
        if (Find(id) is null) { if (file is not null) Drop(file); return; } // removed while it was being made
        Change(id, i => i with { State = state, Note = note.Length > 0 ? note[..Math.Min(note.Length, 600)] : null, File = file, Maker = maker, Took = (int)(DateTimeOffset.Now - started).TotalSeconds });
    }

    internal void Pause(bool on)
    {
        if (closed) return;
        Paused = on;
        store.Save("factory-paused", on);
        if (!on) _ = RunAsync();
    }

    /// <summary>Stops the one being made, or takes a waiting one out of the line.</summary>
    internal void Stop(string id)
    {
        if (Find(id) is { State: "working" }) stop?.Cancel();
        else if (Find(id) is { State: "waiting" }) Change(id, i => i with { State = "stopped" });
    }

    internal void Keep(string id) => Change(id, i => i with { Keep = !i.Keep });

    internal void Remove(string id)
    {
        if (Find(id) is not { } item) return;
        if (item.State == "working") stop?.Cancel();
        items.RemoveAll(i => i.Id == id);
        if (item.File is { } file) Drop(file);
        foreach (var clip in item.Reel?.Clips ?? []) if (!Uses(clip)) DropClip(clip);
        Save();
    }

    /// <summary>Saves a character with its own copy of the picture, so removing a shot from the gallery never breaks it.</summary>
    internal void SaveCharacter(FactoryCharacter who, string? picture)
    {
        if (picture is not null)
        {
            Directory.CreateDirectory(Folder);
            var copy = Path.Combine(Folder, "who-" + Guid.NewGuid().ToString("N") + Path.GetExtension(picture).ToLowerInvariant());
            File.Copy(picture, copy);
            if (Who(who.Id)?.Picture is { } old) Drop(old);
            who = who with { Picture = copy };
        }
        var at = characters.FindIndex(c => c.Id == who.Id);
        if (at < 0) characters.Add(who); else characters[at] = who;
        store.Save("factory-characters", characters);
    }

    internal void RemoveCharacter(string id)
    {
        if (Who(id)?.Picture is { } picture) Drop(picture);
        characters.RemoveAll(c => c.Id == id);
        store.Save("factory-characters", characters);
    }

    private FactoryItem Change(string id, Func<FactoryItem, FactoryItem> change)
    {
        var at = items.FindIndex(i => i.Id == id);
        if (at < 0) throw new InvalidOperationException("That one is no longer in the gallery.");
        items[at] = change(items[at]);
        Save();
        return items[at];
    }

    private void Save() { if (!closed) store.Save("factory-items", items); }

    /// <summary>AgentDeck is closing: ends the render and leaves its shot saved as unfinished, to start over next time.</summary>
    internal void Close() { closed = true; Paused = true; stop?.Cancel(); }

    /// <summary>The footage with this id, or null. Ids come from the page, so anything that is not one of ours finds nothing.</summary>
    internal string? Clip(string? id) => id is not null && System.Text.RegularExpressions.Regex.IsMatch(id, "^clip-[0-9a-f]{32}$") ? ReelEditor.Kinds.Select(k => Path.Combine(Folder, id + k)).FirstOrDefault(File.Exists) : null;
    private bool Uses(string clip) => items.Any(i => i.Reel?.Clips.Contains(clip, StringComparer.OrdinalIgnoreCase) == true);
    private void DropClip(string clip) { Drop(clip); Drop(clip + ".jpg"); Drop(clip + ".json"); }

    /// <summary>Footage added but never made into a reel, and half-made reels, go after two days. A finished reel keeps its footage so it can be changed.</summary>
    private void SweepFootage()
    {
        if (!Directory.Exists(Folder)) return;
        var old = DateTime.UtcNow.AddDays(-2);
        try
        {
            foreach (var file in Directory.GetFiles(Folder, "clip-*").Where(f => File.GetLastWriteTimeUtc(f) < old))
                if (!items.Any(i => i.Reel?.Clips.Any(c => file.StartsWith(c, StringComparison.OrdinalIgnoreCase)) == true)) Drop(file);
            foreach (var work in Directory.GetDirectories(Folder, "reel-*").Where(d => Directory.GetLastWriteTimeUtc(d) < old)) Directory.Delete(work, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Only files the factory made.
    private void Drop(string file)
    {
        if (!Path.GetFullPath(file).StartsWith(Path.GetFullPath(Folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(file); File.Delete(SmallOf(file)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string SmallOf(string picture) => picture + ".small.jpg";

    /// <summary>A light copy of a picture for the grid, made once.</summary>
    internal static string Small(string picture)
    {
        var small = SmallOf(picture);
        if (File.Exists(small)) return small;
        var from = Read(picture);
        var scale = Math.Min(1, 560.0 / from.PixelWidth);
        var jpg = new JpegBitmapEncoder { QualityLevel = 85 };
        jpg.Frames.Add(BitmapFrame.Create(new TransformedBitmap(from, new ScaleTransform(scale, scale))));
        var part = small + Guid.NewGuid().ToString("N"); // two pages can ask at once
        using (var to = File.Create(part)) jpg.Save(to);
        File.Move(part, small, true);
        return small;
    }

    /// <summary>A copy of a picture filling exactly this size, cropped at the edges and never squashed: what a render starts from.</summary>
    internal static string Fit(string picture, int width, int height, string folder)
    {
        if (!File.Exists(picture)) throw new InvalidOperationException("The picture this starts from is gone. Pick another one.");
        var from = Read(picture);
        var scale = Math.Max((double)width / from.PixelWidth, (double)height / from.PixelHeight);
        int wide = Math.Max(width, (int)Math.Round(from.PixelWidth * scale)), high = Math.Max(height, (int)Math.Round(from.PixelHeight * scale));
        var sized = new TransformedBitmap(from, new ScaleTransform((double)wide / from.PixelWidth, (double)high / from.PixelHeight));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(new CroppedBitmap(sized, new((sized.PixelWidth - width) / 2, (sized.PixelHeight - height) / 2, width, height))));
        Directory.CreateDirectory(folder);
        var fitted = Path.Combine(folder, "start-" + Guid.NewGuid().ToString("N") + ".png");
        using var to = File.Create(fitted);
        png.Save(to);
        return fitted;
    }

    private static BitmapSource Read(string picture)
    {
        using var file = File.OpenRead(picture);
        var image = BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    private static void StayAwake(bool on) => _ = SetThreadExecutionState(on ? 0x80000001u : 0x80000000u); // the screen may still turn off
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
}
