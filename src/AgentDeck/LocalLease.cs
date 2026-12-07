using System.IO;

namespace AgentDeck;

internal static class LocalLease
{
    public static async Task<FileStream> AcquireAsync(string path, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!CapabilityRegistry.SafePath(path))
                throw new UnauthorizedAccessException("An AgentDeck lock must use a direct path.");
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
            {
                await Task.Delay(200, ct);
            }
        }
    }
}
