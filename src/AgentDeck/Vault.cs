using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>A saved login. The password is encrypted for this Windows user (DPAPI); the model only ever sees Label, Site and Username.</summary>
internal sealed record VaultEntry(string Label, string Site, string Username, string Secret);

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
}
