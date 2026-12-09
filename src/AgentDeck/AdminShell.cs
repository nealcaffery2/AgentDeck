using System.Diagnostics;
using System.IO;

namespace AgentDeck;

// Runs a user-approved script in an elevated PowerShell. UseShellExecute with "runas" shows the Windows UAC prompt;
// output cannot be piped across elevation, so the script writes it to a log that AgentDeck reads back.
internal static class AdminShell
{
    public static async Task<(int ExitCode, string Output)> RunAsync(string command, string folder)
    {
        Directory.CreateDirectory(folder);
        var id = Guid.NewGuid().ToString("N");
        var script = Path.Combine(folder, id + ".ps1");
        var log = Path.Combine(folder, id + ".log");
        await File.WriteAllTextAsync(script, command, new System.Text.UTF8Encoding(true));
        using var shell = Process.Start(new ProcessStartInfo("powershell.exe", Arguments(script, log))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Minimized,
        }) ?? throw new InvalidOperationException("Windows did not start PowerShell.");
        await shell.WaitForExitAsync();
        var output = File.Exists(log) ? await File.ReadAllTextAsync(log) : "";
        return (shell.ExitCode, output.Length > 20000 ? output[..20000] + "\n… (cut at 20,000 characters)" : output.TrimEnd());
    }

    // -EncodedCommand avoids every quoting layer between ShellExecute and PowerShell.
    internal static string Arguments(string script, string log)
    {
        var wrapper = $"& '{script.Replace("'", "''")}' *>&1 | Out-File -Encoding utf8 -Width 400 '{log.Replace("'", "''")}'; exit $LASTEXITCODE";
        return "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(wrapper));
    }
}
