using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace AgentDeck;

public partial class MainWindow
{
    internal static string DownloadFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "AgentDeck");

    // The server suggests the name; only its last segment is kept, and an existing file is never overwritten.
    internal static string DownloadPath(string folder, string? suggested)
    {
        var name = Path.GetFileName((suggested ?? "").Replace('/', '\\'));
        name = string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.');
        if (name.Length == 0) name = "download";
        if (name.Length > 120) name = name[..120];
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var path = Path.Combine(folder, name);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{stem} ({i}){extension}");
        return path;
    }

    // Starts a download in the visible browser tab (by URL or by clicking a link) and reports the saved file only after
    // WebView2 says it completed, with its size and SHA-256 so the caller can verify the artifact.
    internal async Task<string> BrowserDownloadAsync(string? url, string? click, Func<string, Task<bool>> approve, TimeSpan timeout, string? folder = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) == string.IsNullOrWhiteSpace(click)) return "Error: give either url or click (a CSS selector or the link's visible text).";
        Uri? address = null;
        if (url is not null && (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out address) || address.Scheme is not ("http" or "https")))
            return "Error: url must be an absolute http or https address.";
        folder ??= DownloadFolder;
        Directory.CreateDirectory(folder);
        var core = (await OpenBrowserForAgentAsync()).CoreWebView2;
        var started = new TaskCompletionSource<CoreWebView2DownloadOperation?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Starting(object? sender, CoreWebView2DownloadStartingEventArgs e)
        {
            if (started.Task.IsCompleted) return; // only the first download belongs to this call
            var operation = e.DownloadOperation;
            var target = DownloadPath(folder, e.ResultFilePath);
            var size = operation.TotalBytesToReceive is > 0 and var total ? $" ({total / 1048576d:0.#} MB)" : "";
            var host = Uri.TryCreate(operation.Uri, UriKind.Absolute, out var source) ? source.Host : operation.Uri;
            var deferral = e.GetDeferral();
            Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    if (await approve($"Download {Path.GetFileName(target)}{size} from {host} into {folder}?"))
                    {
                        e.ResultFilePath = target;
                        e.Handled = true; // the agent reports the result; no browser download flyout
                        started.TrySetResult(operation);
                    }
                    else { e.Cancel = true; started.TrySetResult(null); }
                }
                finally { deferral.Complete(); }
            });
        }
        core.DownloadStarting += Starting;
        try
        {
            if (address is not null) { Log("Agent downloading " + address.AbsoluteUri); core.Navigate(address.AbsoluteUri); }
            else
            {
                Log("Agent clicked to download: " + click);
                var clicked = await PageScriptAsync(core, "(q=>{let el=null;try{el=document.querySelector(q)}catch{}" +
                    "if(!el){const t=q.trim().toLowerCase();el=[...document.querySelectorAll('a,button,[role=button],input[type=submit]')].find(x=>(x.innerText||x.value||x.getAttribute('aria-label')||'').trim().toLowerCase().includes(t))}" +
                    "if(!el)return 'none';el.click();return 'clicked'})(" + JsonSerializer.Serialize(click) + ")");
                if (clicked.Contains("none")) return $"Error: no element matching \"{click}\" on {core.Source}. Use browser_read to find the link.";
            }
            if (await Task.WhenAny(started.Task, Task.Delay(TimeSpan.FromSeconds(30), ct)) != started.Task)
            {
                ct.ThrowIfCancellationRequested();
                return $"Error: no download started within 30 seconds. The page is {core.DocumentTitle} at {core.Source}; it may need another click or a sign-in.";
            }
            var download = await started.Task;
            if (download is null) return "Error: the user declined this download.";
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Changed(object? s, object e) { if (download.State != CoreWebView2DownloadState.InProgress) finished.TrySetResult(); }
            download.StateChanged += Changed;
            Changed(null, EventArgs.Empty);
            // Stop cancels the transfer too, not only the wait: a stopped task should not keep filling the disk.
            if (await Task.WhenAny(finished.Task, Task.Delay(timeout, ct).ContinueWith(_ => { }, TaskScheduler.Default)) != finished.Task)
            {
                download.Cancel();
                ct.ThrowIfCancellationRequested();
                return $"Error: the download did not finish within {timeout.TotalSeconds:0} seconds and was cancelled.";
            }
            if (download.State != CoreWebView2DownloadState.Completed)
                return $"Error: the download failed ({download.InterruptReason}).";
            var path = download.ResultFilePath;
            // WebView2 normally marks downloads itself; this covers a runtime or policy that does not, so SmartScreen still checks the file.
            NativeTools.MarkFromInternet(path, Uri.TryCreate(download.Uri, UriKind.Absolute, out var from) ? from : null);
            string hash;
            await using (var file = File.OpenRead(path)) hash = Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant();
            var bytes = new FileInfo(path).Length;
            Log($"Agent downloaded {path} ({bytes:N0} bytes)");
            AgentActivity.Report(ActivityKind.File, "Downloaded " + Path.GetFileName(path));
            return JsonSerializer.Serialize(new { saved = path, bytes, sha256 = hash, mime = download.MimeType, source = download.Uri });
        }
        finally { core.DownloadStarting -= Starting; }
    }
}
