using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AgentDeck;

/// <summary>The fit check before a local run: idle Ollama models make room, models in use and models too big for the card do not.</summary>
internal static class ModelFitChecks
{
    private const long Gb = 1073741824;
    private static void Check(bool pass, string text) { if (!pass) throw new InvalidOperationException(text); Console.WriteLine("PASS: " + text); }

    public static void Run()
    {
        var pc = new Hardware(32, 16, "GPU", 20, 2);
        var next = new LocalModel("next:12b", ["completion"], Bytes: 9 * Gb);
        JsonElement Loaded(params (string Name, long Bytes)[] models) => JsonSerializer.SerializeToElement(new { models = models.Select(m => new { name = m.Name, size_vram = m.Bytes }) });
        Hardware Room(Hardware now, LocalModel model, JsonElement loaded, string? used = null, params string[] owned) => MainWindow.CreditIdleModels(now, model, loaded, n => n == used, owned);
        var idle = Loaded(("idle:12b", 10 * Gb));

        Check(MainWindow.Fit(next.Bytes, pc) != "Runs on your GPU" && MainWindow.Fit(next.Bytes, Room(pc, next, idle)) == "Runs on your GPU",
            "A model that fits once Ollama evicts an idle one runs without the not enough memory question");
        Check(Room(pc, next, idle, used: "idle:12b") == pc, "A model another run is using is not counted as room");
        Check(Room(pc, next, Loaded(("idle:12b", 10 * Gb), ("busy:4b", 3 * Gb)), used: "busy:4b").AvailableVram == 12, "Only the idle one of two loaded models is counted");
        Check(Room(pc, next, Loaded(("NEXT:12b", 5 * Gb)), used: "NEXT:12b").AvailableVram == 7, "The model's own loaded weights are not charged twice, even while another chat uses it");
        var full = Room(pc, next, Loaded(("a", 12 * Gb), ("b", 12 * Gb)));
        Check(full.AvailableVram == pc.VramGb && MainWindow.Fit(20 * Gb, full) != "Runs on your GPU", "Room is capped at the card's total, so a model too big for the card still asks");
        Check(MainWindow.Fit(next.Bytes, Room(pc, next, Loaded(("small:1b", Gb)))) != "Runs on your GPU", "Too little idle memory still asks");
        Check(Room(pc, next, Loaded()) == pc && Room(pc, next, JsonSerializer.SerializeToElement(new { error = "x" })) == pc
            && Room(pc, next, JsonSerializer.SerializeToElement(new { models = new object[] { new { name = "cpu", size_vram = 0 }, new { name = "odd", size_vram = "9" } } })) == pc,
            "Nothing loaded, a model on the CPU or an unreadable reply adds no room");
        var unknown = pc with { AvailableVram = -1 };
        Check(Room(unknown, next, idle) == unknown, "An unknown free reading stays unknown");
        var gguf = next with { GgufPath = @"C:\models\next.gguf" };
        Check(Room(pc, gguf, idle) == pc && Room(pc, gguf, idle, null, "idle:12b").AvailableVram == 12, "A GGUF run counts only the Ollama models AgentDeck loaded and will unload itself");

        MemoryLeft(pc, next, idle, Room);

        TestWindow.Run(Path.Combine(Path.GetTempPath(), "AgentDeck-fit", Guid.NewGuid().ToString("N")), (window, _) =>
        {
            Project first = new("fit-a", "A", null, ""), second = new("fit-b", "B", null, "");
            window.SetProjectsForTests(first, second);
            bool Used(string name) => (bool)window.Invoke("ModelInUse", name)!;
            var model = new LocalModel("chat:8b", ["completion"]); // no size: placed at once, no hardware reading
            Check(ReferenceEquals(window.Invoke("PlaceModel", model, "hello", null, null, null), model) && !Used("chat:8b"), "A model is not in use before its chat runs");
            using var stop = new CancellationTokenSource();
            window.Invoke("BeginRun", first, new List<Entry>(), stop, false);
            try
            {
                window.Field("project", second);
                Check(Used("CHAT:8b") && Used("agentdeck-hermes-0123456789abcdef:64k") && !Used("other:8b"), "While a chat runs, its model and the Hermes and Ultron copies are in use, seen from another chat");
            }
            finally { window.Field("project", first); window.Invoke("EndRun", first.Id); }
            Check(!Used("chat:8b") && !Used("agentdeck-hermes-0123456789abcdef:64k"), "When the run ends its model is idle again");

            // Fits on the 24 GB card, but Windows has 11 GB left: the case that crashed other open apps with no warning.
            LocalModel big = new("big:12b", ["completion"], Bytes: 9 * Gb), small = new("small:4b", ["completion"], Bytes: 3 * Gb), tiny = new("tiny:1b", ["completion"], Bytes: Gb),
                blind = new("blind:5b", [], Bytes: 4 * Gb);
            var roster = new Roster(false, false, [big, tiny, small, blind]);
            var needs = TaskNeeds.Analyze("hello", null, false);
            var card = new Hardware(64, 24, "GPU", 30, CommitGb: 11);
            object? Place(Hardware on, string? press)
            {
                string[] seen = [];
                if (press is not null) window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
                {
                    var ask = Application.Current.Windows.OfType<Window>().Single(w => w.Title == "Not enough free memory");
                    var buttons = Buttons(ask).ToArray();
                    seen = [.. buttons.Select(b => b.Content?.ToString() ?? "")];
                    if (buttons.FirstOrDefault(b => b.Content as string == press) is { } hit) hit.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else ask.Close();
                });
                var placed = window.Invoke("PlaceModel", big, "hello", roster, on, needs);
                if (press is not null) Check(seen.Contains(press), $"The memory question offers \"{press}\"");
                return placed;
            }
            Check(ReferenceEquals(Place(card with { CommitGb = 40 }, null), big), "With memory to spare the model runs with no question");
            Check(ReferenceEquals(Place(card, "Use small:4b (3.0 GB)"), small), "A GPU-sized model asks when Windows is short of memory, and offers the largest lighter model that fits and can do the task");
            Check(Place(card, "Cancel") is null && LocalMemory.Approved.Value is null, "Cancel sends nothing and approves nothing");
            Check(ReferenceEquals(Place(card, "Run here anyway"), big) && LocalMemory.Approved.Value == "big:12b", "Run here anyway approves that model for this run");
            LocalMemory.Approved.Value = null;
            return Task.CompletedTask;
        });
    }

    private static IEnumerable<Button> Buttons(DependencyObject root) => LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()
        .SelectMany(child => child is Button button ? [button] : Buttons(child));

    /// <summary>Windows memory (RAM plus page file) can run out while the model still fits the GPU.</summary>
    private static void MemoryLeft(Hardware pc, LocalModel next, JsonElement idle, Func<Hardware, LocalModel, JsonElement, string?, string[], Hardware> room)
    {
        var old = LocalMemory.FreeGb;
        try
        {
            Check(ComputeHost.CommitFreeGb() is > 0, "The memory Windows has left is read on this PC");
            Check(LocalMemory.Short(9 * Gb, 14.4) && !LocalMemory.Short(9 * Gb, 14.5) && !LocalMemory.Short(9 * Gb, null) && !LocalMemory.Short(0, 1),
                "A 9 GB model needs 14.5 GB left: its size, 1.5 GB to run and 4 GB for open apps. An unknown reading or size never blocks");
            var busy = pc with { CommitGb = 5 };
            Check(room(busy, next, idle, null, ["idle:12b"]).CommitGb == 15 && room(busy, next, idle, null, []).CommitGb == 5, "Only an idle model AgentDeck loaded counts as Windows memory it can free");
            LocalModel small = new("small:4b", ["completion"], Bytes: 3 * Gb), warm = next with { Name = "warm:12b", Loaded = true };
            var roster = new Roster(false, false, [next, small, warm]);
            Check(CapabilityRouter.FitsGpu(roster, 24, false, 10).Models.SequenceEqual([small, warm]) && CapabilityRouter.FitsGpu(roster, -1, false, 10).Models.SequenceEqual([small, warm])
                && CapabilityRouter.FitsGpu(roster, 24, false, 40).Models.Length == 3, "Automatic routing skips a cold model that would leave Windows short of memory");
            LocalMemory.FreeGb = () => 6;
            string? refused = null;
            try { OllamaClient.RunAsync(next with { Name = "agentdeck-test-never-installed:9b" }, "hello", [], _ => { }, new CancellationTokenSource(60000).Token).GetAwaiter().GetResult(); }
            catch (InvalidOperationException ex) { refused = ex.Message; }
            Check(refused?.StartsWith("Not enough free memory to load agentdeck-test-never-installed:9b", StringComparison.Ordinal) == true, "A run with no window to ask in is refused before the model loads");
            LocalMemory.Approved.Value = next.Name;
            Check(!LocalMemory.Blocks(next.Name, next.Bytes) && LocalMemory.Blocks("other:12b", next.Bytes), "Run here anyway covers only the model the user approved");
            LocalMemory.Approved.Value = null; LocalMemory.Checking = false;
            Check(!LocalMemory.Blocks(next.Name, next.Bytes), "Turning the check off in Settings stops it everywhere");
        }
        finally { LocalMemory.FreeGb = old; LocalMemory.Checking = true; LocalMemory.Approved.Value = null; }
    }
}
