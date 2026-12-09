using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>A saved login. The password is encrypted for this Windows user (DPAPI); the model only ever sees Label, Site and Username.</summary>
internal sealed record VaultEntry(string Label, string Site, string Username, string Secret);

/// <summary>A named API key (OPENAI_API_KEY style). Encrypted for this Windows user like passwords.</summary>
internal sealed record ApiKey(string Name, string Secret);

internal sealed record VaultAudit(DateTimeOffset At, string Label, string Host, string Field, bool Allowed, string? Reason = null);

/// <summary>
/// Login vault for browser agents. Agents write a placeholder such as {{vault:github.password}} where a password goes;
/// the browser proxy swaps in the real value only when the page in Chrome belongs to the entry's site, and scrubs it from replies.
/// </summary>
internal static partial class Vault
{
    static readonly byte[] Salt = "AgentDeck.Vault.v1"u8.ToArray();

    [GeneratedRegex(@"\{\{vault:([A-Za-z0-9 _-]{1,40})\.(username|password)\}\}")]
    private static partial Regex Placeholder();

    public static string Protect(string secret) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Salt, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), Salt, DataProtectionScope.CurrentUser));

    public static List<VaultEntry> Load(DeckStore store) => store.Load("vault", new List<VaultEntry>());

    public static void Add(DeckStore store, string label, string site, string username, string password)
    {
        label = label.Trim();
        site = NormalizeSite(site);
        if (!Regex.IsMatch(label, "^[A-Za-z0-9 _-]{1,40}$")) throw new InvalidOperationException("Use letters, numbers, spaces, dashes or underscores in the label.");
        if (site.Length == 0) throw new InvalidOperationException("Enter the site, for example github.com.");
        if (password.Length == 0) throw new InvalidOperationException("Enter a password.");
        var entries = Load(store).Where(e => !e.Label.Equals(label, StringComparison.OrdinalIgnoreCase)).ToList();
        entries.Add(new VaultEntry(label, site, username.Trim(), Protect(password)));
        store.Save("vault", entries);
    }

    public static void Remove(DeckStore store, string label) =>
        store.Save("vault", Load(store).Where(e => !e.Label.Equals(label, StringComparison.OrdinalIgnoreCase)).ToList());

    /// <summary>github.com from "https://www.github.com/login". The site is what a page host must belong to.</summary>
    public static string NormalizeSite(string site)
    {
        site = site.Trim().ToLowerInvariant();
        if (Uri.TryCreate(site.Contains("://") ? site : "https://" + site, UriKind.Absolute, out var uri)) site = uri.Host;
        return site.StartsWith("www.") ? site[4..] : site;
    }

    public static bool HostMatches(string site, string host)
    {
        host = host.ToLowerInvariant();
        return host == site || host.EndsWith("." + site);
    }

    public static bool HasPlaceholder(string text) => text.Contains("{{vault:");

    /// <summary>Replaces placeholders with real values. Fails closed: unknown label, or a page that is not the entry's site, throws.</summary>
    public static string Resolve(string text, IReadOnlyList<VaultEntry> entries, string? pageHost, Action<VaultAudit> audit) =>
        Placeholder().Replace(text, m =>
        {
            var label = m.Groups[1].Value;
            var field = m.Groups[2].Value;
            var entry = entries.FirstOrDefault(e => e.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
            if (entry is null) { audit(new(DateTimeOffset.Now, label, pageHost ?? "", field, false, "unknown label")); throw new InvalidOperationException($"No saved login named '{label}'."); }
            if (pageHost is null || !HostMatches(entry.Site, pageHost))
            {
                audit(new(DateTimeOffset.Now, label, pageHost ?? "unknown", field, false, "page does not match site"));
                throw new InvalidOperationException($"Refused: the page in Chrome ({pageHost ?? "unknown"}) is not {entry.Site}, so '{label}' was not filled.");
            }
            audit(new(DateTimeOffset.Now, label, pageHost, field, true));
            return field == "username" ? entry.Username : Unprotect(entry.Secret);
        });

    /// <summary>Removes every saved password from text on its way back to a model.</summary>
    public static string Scrub(string text, IReadOnlyList<string> secrets)
    {
        foreach (var secret in secrets)
            if (secret.Length >= 6) text = text.Replace(secret, "[vault secret]");
        return text;
    }

    /// <summary>What the model is told: labels, sites and usernames only, plus how to ask for a fill.</summary>
    public static string Prompt(IReadOnlyList<VaultEntry> entries) => entries.Count == 0 ? "" :
        "\n\nSaved logins (never ask the user for these passwords, and never type a password yourself). To sign in, type the placeholder text exactly; " +
        "AgentDeck fills the real value only on the matching site:\n" +
        string.Join("\n", entries.Select(e => $"- {e.Label} ({e.Site}): {{{{vault:{e.Label}.username}}}} and {{{{vault:{e.Label}.password}}}}"));

    // ---- API keys: add one, or import a whole .env file at once ----
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Loaded = new(StringComparer.OrdinalIgnoreCase);

    public static List<ApiKey> LoadKeys(DeckStore store) => store.Load("apikeys", new List<ApiKey>());

    /// <summary>Decrypts saved keys into memory so code can read them. Call at startup and after any change.</summary>
    public static void ReloadKeys(DeckStore store)
    {
        Loaded.Clear();
        foreach (var key in LoadKeys(store))
            try { Loaded[key.Name] = Unprotect(key.Secret); } catch (System.Security.Cryptography.CryptographicException) { } // saved under another Windows user: skipped
    }

    /// <summary>A saved key, else the environment variable of the same name, else null.</summary>
    public static string? Key(string name) =>
        Loaded.TryGetValue(name, out var value) ? value : Environment.GetEnvironmentVariable(name) is { Length: > 0 } env ? env : null;

    public static IReadOnlyList<string> KeyValues() => [.. Loaded.Values];

    public static void SaveKey(DeckStore store, string name, string value)
    {
        name = name.Trim();
        if (!Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]{0,63}$")) throw new InvalidOperationException("Key names use letters, numbers and underscores, like OPENAI_API_KEY.");
        if (value.Length == 0) throw new InvalidOperationException("Enter the key value.");
        var keys = LoadKeys(store).Where(k => !k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        keys.Add(new ApiKey(name, Protect(value)));
        store.Save("apikeys", keys.OrderBy(k => k.Name, StringComparer.OrdinalIgnoreCase).ToList());
        ReloadKeys(store);
    }

    public static void RemoveKey(DeckStore store, string name)
    {
        store.Save("apikeys", LoadKeys(store).Where(k => !k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList());
        ReloadKeys(store);
    }

    /// <summary>Reads .env lines (NAME=value, export NAME=value, quotes, # comments) or a JSON object of names to values.</summary>
    public static List<(string Name, string Value)> ParseEnv(string text)
    {
        var found = new List<(string, string)>();
        text = text.Trim();
        if (text.StartsWith('{'))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == System.Text.Json.JsonValueKind.String) found.Add((p.Name, p.Value.GetString()!));
            return found;
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ")) line = line[7..].TrimStart();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]) value = value[1..^1];
            else if (value.IndexOf(" #", StringComparison.Ordinal) is var hash and > 0) value = value[..hash].TrimEnd();
            found.Add((line[..eq].Trim(), value));
        }
        return found;
    }

    /// <summary>Saves every valid entry from pasted text. Returns how many were saved and how many lines were skipped.</summary>
    public static (int Saved, int Skipped) ImportEnv(DeckStore store, string text)
    {
        int saved = 0, skipped = 0;
        foreach (var (name, value) in ParseEnv(text))
        {
            try { SaveKey(store, name, value); saved++; } catch (InvalidOperationException) { skipped++; }
        }
        return (saved, skipped);
    }

    public static string Mask(string value) => value.Length <= 8 ? "••••" : "••••" + value[^4..];
}
