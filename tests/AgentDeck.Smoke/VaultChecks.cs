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

internal static class KeyChecks
{
    public static void Run()
    {
        var db = Path.Combine(Path.GetTempPath(), "AgentDeck-vault", Guid.NewGuid().ToString("N") + ".db");
        using var store = new DeckStore(db);
        var parsed = Vault.ParseEnv("# comment\nexport TYPESAFE_API_KEY=\"ts_abc123456789\"\nOPENAI_API_KEY='sk-test'\nPLAIN=value # trailing\nbad line\n1BAD=x");
        Require(parsed.Count == 5 && parsed[0] == ("TYPESAFE_API_KEY", "ts_abc123456789") && parsed[1].Item2 == "sk-test" && parsed[2].Item2 == "value", ".env text parses with export, quotes and comments");
        Require(Vault.ParseEnv("{\"A_KEY\":\"one\",\"N\":5}").Count == 1, "JSON object imports string values only");
        var (saved, skipped) = Vault.ImportEnv(store, "TYPESAFE_API_KEY=ts_abc123456789\nOPENAI_API_KEY=sk-test-1234\n1BAD=x");
        Require(saved == 2 && skipped == 1, "Bulk import saves valid names and skips invalid ones");
        Require(Vault.Key("typesafe_api_key") == "ts_abc123456789", "Saved key is readable by name, case-insensitively");
        var file = string.Concat(new[] { db, db + "-wal" }.Where(File.Exists).Select(f =>
        {
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(s, System.Text.Encoding.Latin1).ReadToEnd();
        }));
        Require(file.Contains("TYPESAFE_API_KEY") && !file.Contains("ts_abc123456789"), "Database holds key names, never key values");
        Require(Vault.Mask("ts_abc123456789") == "••••6789", "Keys are shown masked");
        Vault.RemoveKey(store, "OPENAI_API_KEY");
        Require(Vault.LoadKeys(store).Count == 1 && Vault.Key("OPENAI_API_KEY") is null, "Key can be removed");
        Vault.RemoveKey(store, "TYPESAFE_API_KEY");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
