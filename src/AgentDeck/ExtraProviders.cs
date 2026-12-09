using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentDeck;

// Factory's droid CLI, one-shot and read-only (no --auto): the same pattern as the Codex and Claude adapters.
internal static class DroidClient
{
    public static async Task<AgentResult> RunAsync(string workspace, string prompt, Action<string> delta, CancellationToken ct)
    {
        if (ToolPath.Find("droid") is null)
            throw new InvalidOperationException("Factory droid is not installed. In PowerShell: irm https://app.factory.ai/cli/windows | iex, then droid to sign in.");
        var file = Path.Combine(Path.GetTempPath(), $"agentdeck-droid-{Guid.NewGuid():N}.md");
        await File.WriteAllTextAsync(file, prompt, ct); // a file, not an argument: prompts outgrow the command line
        try
        {
            using var cli = new ProviderProcess("droid", workspace, ["exec", "-o", "text", "-f", file]);
            var text = new StringBuilder();
            while (await cli.ReadLineAsync(ct) is string line)
            {
                text.AppendLine(line);
                delta(line + "\n");
            }
            if (await cli.ExitAsync(ct) != 0)
                throw await cli.FailureAsync("Factory droid", ct);
            return new AgentResult(text.ToString().Trim(), null, null);
        }
        finally { File.Delete(file); }
    }
}
