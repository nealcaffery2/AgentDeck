using System.IO;
using System.Text.Json;

namespace AgentDeck;

// Team projects share their chat through a folder that Syncthing (or any sync tool) keeps identical on every PC. Each PC writes only its own
// file, so two people typing at once never produce a sync conflict; everyone reads all the files and merges them by time.
internal static class TeamChat
{
    public static string Dir(string folder) => Path.Combine(folder, "agentdeck-chat");

    public static void Write(string folder, string machine, IEnumerable<Entry> all)
    {
        var dir = Dir(folder);
        Directory.CreateDirectory(dir);
        var lines = all.Where(e => e.Origin == machine).Select(e => JsonSerializer.Serialize(e));
        var target = Path.Combine(dir, $"chat-{machine}.jsonl");
        var temp = target + ".tmp";
        File.WriteAllLines(temp, lines);
        File.Move(temp, target, true);
    }

    /// <summary>Name, size and write time of every other PC's chat file: when it is unchanged there is nothing new to read.</summary>
    public static string Stamp(string folder, string machine)
    {
        var dir = Dir(folder);
        try
        {
            if (!Directory.Exists(dir)) return "";
            return string.Join("|", new DirectoryInfo(dir).EnumerateFiles("chat-*.jsonl").Where(f => !f.Name.Equals($"chat-{machine}.jsonl", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(f => $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Guid.NewGuid().ToString("N"); } // unreadable now: read again next poll
    }

    public static List<Entry> ReadOthers(string folder, string machine) => ReadOthers(folder, machine, out _);

    /// <summary><paramref name="complete"/> is false when a file could not be read or parsed, so the caller polls it again.</summary>
    public static List<Entry> ReadOthers(string folder, string machine, out bool complete)
    {
        complete = true;
        var result = new List<Entry>();
        var dir = Dir(folder);
        if (!Directory.Exists(dir)) return result;
        string[] files;
        try { files = Directory.GetFiles(dir, "chat-*.jsonl"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { complete = false; return result; } // the share dropped mid-poll
        foreach (var file in files.Where(f => !f.EndsWith($"chat-{machine}.jsonl", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                // Each PC writes only its own file, so an entry claiming another origin (ours included) is forged or corrupt.
                var owner = Path.GetFileNameWithoutExtension(file)["chat-".Length..];
                foreach (var line in File.ReadLines(file))
                    if (JsonSerializer.Deserialize<Entry>(line) is { Id: not null } entry && string.Equals(entry.Origin, owner, StringComparison.OrdinalIgnoreCase)) result.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { complete = false; } // half-synced file: try again next poll
        }
        return result;
    }

    /// <summary>Adds entries from other PCs that are not here yet and returns true when the chat changed.</summary>
    public static bool Merge(List<Entry> into, IEnumerable<Entry> others)
    {
        var known = into.Where(e => e.Id is not null).Select(e => e.Id!).ToHashSet();
        var added = others.Where(e => known.Add(e.Id!)).ToArray();
        if (added.Length == 0) return false;
        into.AddRange(added);
        var ordered = into.Select((e, i) => (e, i)).OrderBy(x => x.e.At ?? DateTimeOffset.MinValue).ThenBy(x => x.i).Select(x => x.e).ToList();
        into.Clear();
        into.AddRange(ordered);
        return true;
    }
}
