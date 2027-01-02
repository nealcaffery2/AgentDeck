namespace AgentDeck;

/// <summary>The memory check before a local model loads. Windows can only promise programs its RAM plus page file; when that runs out, any open app
/// can crash even while RAM still reads as free, and a model on the GPU uses it too.</summary>
internal static class LocalMemory
{
    /// <summary>Left for the apps already open.</summary>
    internal const double ReserveGb = 4;
    /// <summary>Settings, Devices and sharing: check that a local model fits this PC.</summary>
    internal static bool Checking { get; set; } = true;
    /// <summary>The model the user chose to run anyway, for the run that asked and nothing else.</summary>
    internal static readonly AsyncLocal<string?> Approved = new();
    internal static Func<double?> FreeGb { get; set; } = ComputeHost.CommitFreeGb;

    // shortcut: 1.5 GB covers about 8K tokens of context, like MainWindow.Fit; size it from the context if 64K Hermes loads still run out.
    internal static double NeedGb(long bytes) => bytes / 1073741824d + 1.5;

    /// <summary>An unknown size or reading never blocks a model.</summary>
    internal static bool Short(long bytes, double? freeGb) => Checking && bytes > 0 && freeGb is { } free && NeedGb(bytes) + ReserveGb > free;

    internal static bool Blocks(string model, long bytes) => Approved.Value != model && Short(bytes, FreeGb());

    /// <summary>The last stop before weights load, for runs with no window to ask in.</summary>
    internal static void Require(string model, long bytes)
    {
        if (Blocks(model, bytes))
            throw new InvalidOperationException($"Not enough free memory to load {model}: it needs about {NeedGb(bytes):0.0} GB and Windows has {FreeGb():0.0} GB left for all apps. " +
                $"AgentDeck keeps {ReserveGb:0} GB free so other apps do not crash. Close some apps or pick a smaller local model.");
    }

    /// <summary>The largest smaller model on this PC that is already loaded or fits in the memory left.</summary>
    internal static LocalModel? Lighter(IEnumerable<LocalModel> models, LocalModel than, double? freeGb) => models
        .Where(m => m.Source == "local" && CapabilityRouter.UsesThisGpu(m) && m.Completion && m.Bytes > 0 && m.Bytes < than.Bytes
            && ModelCatalog.RentalGb(m.Name) == 0 && (m.Loaded || !Short(m.Bytes, freeGb)))
        .MaxBy(m => m.Bytes);
}
