using System.IO;
using AgentDeck;

internal static class VaultChecks
{
    public static void Run()
    {
        var db = Path.Combine(Path.GetTempPath(), "AgentDeck-vault", Guid.NewGuid().ToString("N") + ".db");
        Directory.CreateDirectory(Path.GetDirectoryName(db)!);
        using var store = new DeckStore(db);
        const string secret = "Hunter2-correct-horse";
        Vault.Add(store, "github", "https://www.GitHub.com/login", "trevor", secret);
        var entries = Vault.Load(store);
        Require(entries.Count == 1 && entries[0].Site == "github.com", "Site is normalized to its host");
        Require(!entries[0].Secret.Contains(secret) && Vault.Unprotect(entries[0].Secret) == secret, "Password is stored encrypted and decrypts for this user");
        var raw = string.Concat(new[] { db, db + "-wal" }.Where(File.Exists).Select(f =>
        {
            using var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, System.Text.Encoding.Latin1);
            return reader.ReadToEnd();
        }));
        Require(raw.Contains("github.com") && !raw.Contains(secret), "Database files never hold the plain password");

        var log = new List<VaultAudit>();
        Require(Vault.Resolve("{{vault:github.password}}", entries, "gist.github.com", log.Add) == secret, "Placeholder fills on the saved site and its subdomains");
        Require(Vault.Resolve("user={{vault:github.username}}", entries, "github.com", log.Add) == "user=trevor", "Username placeholder fills inside text");
        Throws(() => Vault.Resolve("{{vault:github.password}}", entries, "github.com.evil.io", log.Add), "Look-alike host is refused");
        Throws(() => Vault.Resolve("{{vault:github.password}}", entries, null, log.Add), "Unknown page is refused");
        Throws(() => Vault.Resolve("{{vault:nope.password}}", entries, "github.com", log.Add), "Unknown label is refused");
        Require(log.Count(a => a.Allowed) == 2 && log.Count(a => !a.Allowed) == 3, "Every fill and refusal is audited");
        Require(!Vault.Prompt(entries).Contains(secret) && Vault.Prompt(entries).Contains("{{vault:github.password}}"), "Model prompt lists placeholders, not passwords");
        Require(Vault.Scrub($"value is {secret}!", [secret]) == "value is [vault secret]!", "Replies are scrubbed of saved passwords");
        Vault.Remove(store, "GitHub");
        Require(Vault.Load(store).Count == 0, "Entry can be removed");
    }

    static void Throws(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: " + message); return; }
        throw new InvalidOperationException(message);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
