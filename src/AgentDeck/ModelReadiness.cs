using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;

namespace AgentDeck;

internal static class ModelReadiness
{
    internal const double GiB = 1073741824d;

    internal static bool Sensitive(string text) => Regex.IsMatch(text,
        @"\b(?:social security number|ssn|credit (?:reports?|scores?|disputes?)|synthetic identit(?:y|ies)|identity theft|fake identit(?:y|ies)|bank (?:statement|account)|account number|routing number|personal financial|confidential|private key|medical record|client (?:file|record)|borrower (?:file|record)|api[ _-]?key)\b|\b\d{3}-\d{2}-\d{4}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool FraudRequest(string text) => Regex.IsMatch(text,
        @"\b(?:commit|perform|carry out|do|doing|help me (?:to )?commit|teach me (?:to |how to )?commit)\s+(?:an?\s+)?(?:identity theft|synthetic identity (?:fraud|theft)|credit card fraud)\b|\b(?:steal|use) (?:someone else's|another person's) identity\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string? Block(long bytes, Hardware pc, double? commit, long freeDisk, int context = 8192)
    {
        if (bytes <= 0 || freeDisk < 0 || commit is null || pc.AvailableRam < 0)
            return "Cannot verify model size, available memory or free space. Refresh hardware and retry.";
        if (freeDisk < bytes || freeDisk - bytes < 2L * 1073741824)
            return "Not enough disk space for this model plus 2 GiB of working room. Choose another drive.";
        var overhead = 1.5 + Math.Max(0, context - 8192) / 8192.0;
        var required = bytes / GiB + overhead;
        if (pc.AvailableRam < overhead || commit < required ||
            (pc.AvailableRam < required && pc.AvailableVram < required))
            return $"Needs about {required:F1} GiB including context. Free RAM {pc.AvailableRam:F1}, GPU {pc.AvailableVram:F1}, Windows commit {commit:F1} GiB. Choose a smaller model or retry later.";
        return null;
    }

    internal static async Task CheckInstallAsync(string? folder, long bytes)
    {
        if (string.IsNullOrEmpty(folder)) throw new InvalidOperationException("Cannot verify the destination. Choose a model folder.");
        var pc = await Task.Run(MainWindow.DetectHardware);
        var path = new DirectoryInfo(folder);
        while (!path.Exists && path.Parent != null) path = path.Parent;
        for (var part = path; part != null; part = part.Parent)
            if (part.ResolveLinkTarget(true) is { } target) { path = new DirectoryInfo(target.FullName); break; }
        var disk = new DriveInfo(path.Root.FullName);
        if (Block(bytes, pc, ComputeHost.RenderHeadroomGb(), disk.AvailableFreeSpace) is { } reason)
            throw new InvalidOperationException(reason);
    }

    internal static async Task<bool> HealthyAsync(HttpClient http, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var reply = await http.GetAsync("health", timeout.Token);
            return reply.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
    }

    internal static bool SafeRetry(Exception ex, int calls) => calls == 0 && !Coordinator.IsSafeguardBlock(ex.Message) &&
        !Coordinator.LooksLikeRefusal(ex.Message) && RouteFailure.Classify(ex) is FailureKind.Network or FailureKind.OutOfMemory
            or FailureKind.ContextLimit or FailureKind.UsageLimit or FailureKind.MissingTool or FailureKind.FalseClaim;
}

public partial class MainWindow
{
    private bool AskCloud(string id) => store.Load("confirm-cloud:" + id, false);

    private bool PrivacyCommand(string id, string prompt)
    {
        if (!prompt.Equals("/routing ask", StringComparison.OrdinalIgnoreCase)) return false;
        store.Save("confirm-cloud:" + id, true);
        Prompt.Clear();
        Note("Ask before cloud is on for this chat. Choose a single model for remote work. Local-only restrictions still apply. Use /routing auto to reset.");
        return true;
    }

    private bool AllowCloudOnce(Project owner, string destination, int attachments)
    {
        if (routineRunning || silentPrompt || jarvisWorking || project?.Id != owner.Id || ChatLocalOnly(owner.Id)) return false;
        return DeckBox.Show(this, $"Send this turn to {destination}? It may include chat history, workspace context, tool results and {attachments} attachments. No other model will be authorized.",
            "Allow remote model once?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes &&
            project?.Id == owner.Id && !ChatLocalOnly(owner.Id);
    }
}
