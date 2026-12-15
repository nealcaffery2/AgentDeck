using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentDeck;

/// <summary>One thing in the Store. Count is lifetime downloads (skills) or monthly uses (connectors); 0 when the source has none.</summary>
internal sealed record StoreItem(string Kind, string Id, string Name, string Publisher, string Summary, long Count, string Category, string[] Tags,
    string? Icon = null, string? McpUrl = null, bool Official = false, DateTimeOffset Created = default, string? Page = null, string? Details = null);

/// <summary>An industry or job kit: skills found by search, connectors from the Store, and the role an agent built from it starts with.</summary>
internal sealed record StorePack(string Name, string Industry, string Blurb, string[] SkillSearches, string[] Connectors, string Role);

// Skills come from ClawHub (public catalog with download counts; Hermes installs from it too), connectors from Smithery
// (use counts) plus official media servers from the MCP registry, pinned so creative work is always one click away.
internal static partial class StoreCatalog
{
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(25), DefaultRequestHeaders = { { "User-Agent", "AgentDeck" } } };
    internal static readonly string[] SkillPeriods = ["All time", "Trending now", "Top rated", "Newest"];
    internal static readonly string[] ConnectorPeriods = ["Most used", "Newest"];

    // Verified in the official MCP registry (registry.modelcontextprotocol.io), 2026-12-11. All sign in in the browser.
    internal static readonly StoreItem[] Create =
    [
        new("connector", "runway", "Runway", "Runway (official)", "Generate and edit video, images, audio and 3D.", 0, "creative", ["Video", "3D", "Image editing"], null, "https://mcp.runwayml.com/mcp", true, Page: "https://runwayml.com"),
        new("connector", "fal", "fal.ai", "fal (official)", "Images, video, audio and 3D from hundreds of models, with editing and upscaling.", 0, "creative", ["Video", "3D", "Image editing", "Music"],
            "https://avatars.githubusercontent.com/u/74778219?s=400&v=4", "https://mcp.fal.ai/mcp-relay", true, Page: "https://fal.ai/mcp"),
        new("connector", "elevenlabs", "ElevenLabs", "ElevenLabs (official)", "Speech, music, sound effects and voice agents.", 0, "creative", ["Music", "Voice", "Transcription"], null, "https://api.us.elevenlabs.io/v1/mcp", true, Page: "https://elevenlabs.io/mcp"),
        new("connector", "assemblyai", "AssemblyAI", "AssemblyAI (official)", "Transcribe, summarize and analyze audio and video.", 0, "creative", ["Transcription"], null, "https://mcp.assemblyai.com/mcp", true, Page: "https://www.assemblyai.com/docs/mcp-server"),
        new("connector", "photoroom", "Photoroom", "usefulapi (third party)", "Remove backgrounds and edit product photos.", 0, "creative", ["Image editing"], null, "https://photoroom.usefulapi.io/mcp", Page: "https://usefulapi.io/photoroom/"),
    ];

    internal static readonly StorePack[] Packs =
    [
        new("Real estate investor", "Real estate", "Comps, deal analysis, seller outreach, contracts and follow-ups.", ["real estate", "property", "contract", "crm", "lead"], ["composio"],
            "Acquisitions assistant. Pulls comps, runs the numbers, drafts seller messages and keeps every lead followed up."),
        new("Marketing agency", "Marketing", "Campaigns, ads, social posts, SEO and reporting.", ["marketing", "seo", "social media", "copywriting", "ads"], ["runway", "elevenlabs", "composio"],
            "Marketing lead. Plans campaigns, writes in the brand voice and ships posts, ads and reports."),
        new("Content creator", "Media", "Video, voiceover, thumbnails, captions and posting.", ["video", "youtube", "thumbnail", "captions", "music"], ["runway", "fal", "elevenlabs", "assemblyai"],
            "Creator's producer. Scripts, records voiceovers, cuts video, makes thumbnails and captions, and schedules posts."),
        new("E-commerce store", "Retail", "Product photos, listings, support replies and inventory.", ["shopify", "ecommerce", "product", "customer support", "inventory"], ["photoroom", "fal", "composio"],
            "Store manager. Writes listings, cleans product photos, answers customers and watches stock."),
        new("Software team", "Technology", "Code review, tests, GitHub, docs and releases.", ["github", "code review", "testing", "documentation", "debug"], [],
            "Software engineer. Reads the code first, makes the smallest change that works and tests it."),
        new("Sales team", "Sales", "Prospecting, outreach sequences, CRM updates and call notes.", ["sales", "prospecting", "outreach", "crm", "email"], ["composio", "assemblyai"],
            "Sales rep. Finds the right people, writes short personal outreach and logs every touch."),
        new("Legal and contracts", "Legal", "Contract review, clause checks, NDAs and summaries.", ["contract", "legal", "nda", "compliance", "pdf"], ["composio"],
            "Legal assistant. Reviews contracts against the playbook and flags what needs a lawyer."),
        new("Finance and bookkeeping", "Finance", "Invoices, expenses, reconciliations and reports.", ["finance", "invoice", "accounting", "spreadsheet", "expense"], ["composio"],
            "Bookkeeper. Keeps invoices, expenses and reports tidy and asks before moving money."),
        new("Research analyst", "Research", "Deep research, sources, summaries and briefs.", ["research", "search", "summarize", "arxiv", "news"], [],
            "Researcher. Finds primary sources, checks claims and writes short briefs with links."),
        new("Podcast and video studio", "Media", "Transcripts, show notes, clips, music beds and dubbing.", ["podcast", "transcription", "audio", "video editing", "music"], ["assemblyai", "elevenlabs", "runway"],
            "Studio producer. Transcribes episodes, writes show notes, cuts clips and adds music and voice."),
        new("3D and game art", "Games", "3D models, textures, concept art and asset cleanup.", ["3d", "blender", "texture", "game", "concept art"], ["fal", "runway"],
            "Technical artist. Turns ideas into 3D assets, textures and concept art ready for the engine."),
        new("Customer support", "Service", "Inbox triage, help-desk replies, FAQs and escalations.", ["customer support", "helpdesk", "faq", "email", "ticket"], ["composio"],
            "Support lead. Answers customers fast and kindly and escalates what needs a person."),
    ];

    [GeneratedRegex(@"\b(music|song|beat|jingle|soundtrack|suno)\b", RegexOptions.IgnoreCase)] private static partial Regex MusicWords();
    [GeneratedRegex(@"\b(video|reel|clip|animation|youtube|tiktok|runway|veo|sora)\b", RegexOptions.IgnoreCase)] private static partial Regex VideoWords();
    [GeneratedRegex(@"\b(3d|mesh|blender|gltf|glb|meshy|tripo)\b", RegexOptions.IgnoreCase)] private static partial Regex ThreeDWords();
    [GeneratedRegex(@"\b(image edit\w*|photo edit\w*|background removal|remove background|inpaint\w*|upscal\w*|retouch\w*|photoshop)\b", RegexOptions.IgnoreCase)] private static partial Regex EditWords();
    [GeneratedRegex(@"\b(transcri\w*|speech.to.text|whisper|subtitles?|captions?)\b", RegexOptions.IgnoreCase)] private static partial Regex TranscribeWords();
    [GeneratedRegex(@"\b(text.to.speech|tts|voice ?over|elevenlabs)\b", RegexOptions.IgnoreCase)] private static partial Regex VoiceWords();
    [GeneratedRegex(@"\b(image|images|picture|illustration|logo|thumbnail|flux|midjourney|stable diffusion)\b", RegexOptions.IgnoreCase)] private static partial Regex ImageWords();

    internal static readonly string[] MediaTags = ["Music", "Video", "3D", "Image editing", "Transcription"];

    internal static string[] TagsFor(string text) => new[]
    {
        MusicWords().IsMatch(text) ? "Music" : null, VideoWords().IsMatch(text) ? "Video" : null, ThreeDWords().IsMatch(text) ? "3D" : null,
        EditWords().IsMatch(text) ? "Image editing" : null, TranscribeWords().IsMatch(text) ? "Transcription" : null,
        VoiceWords().IsMatch(text) ? "Voice" : null, ImageWords().IsMatch(text) ? "Image" : null,
    }.OfType<string>().ToArray();

    private static long Long(this JsonElement node) => node.ValueKind == JsonValueKind.Number && node.TryGetInt64(out var v) ? v : 0;

    private static async Task<JsonElement> Get(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"{new Uri(url).Host} answered {(int)response.StatusCode}.");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct), new JsonDocumentOptions { AllowTrailingCommas = true }).RootElement.Clone();
    }

    // Search results carry the flag on the skill (native.skill.isSuspicious); filtered here too in case the search endpoint ignores the query flag.
    private static bool Clean(JsonElement s) => !s.True("isSuspicious") && !s.Get("skill").True("isSuspicious") && !s.Get("native").Get("skill").True("isSuspicious");

    private static StoreItem Skill(JsonElement s)
    {
        var owner = s.Str("ownerHandle") ?? s.Get("owner").Str("handle") ?? "";
        var slug = s.Str("slug") ?? "";
        var name = s.Str("displayName") ?? slug;
        var summary = s.Str("summary") ?? "";
        var stats = s.Get("stats");
        var downloads = stats.ValueKind == JsonValueKind.Object ? stats.Get("downloads").Long() : s.Get("downloads").Long();
        var category = s.Get("categories").Items().Select(c => c.GetString()).FirstOrDefault(c => c is not null) ?? "other";
        var created = s.Get("createdAt").Long() is > 0 and var ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : default;
        var details = s.Str("description") is { Length: > 0 } d && d != summary ? d : null;
        return new("skill", owner + "/" + slug, name, owner, summary, downloads, category!, TagsFor(name + " " + slug + " " + summary), Created: created,
            Page: $"https://clawhub.ai/{owner}/skills/{slug}", Details: details);
    }

    /// <summary>The top skills for a period and category, with the best music, video, 3D, image editing and transcription skills always in the list.</summary>
    internal static async Task<StoreItem[]> SkillsAsync(string period, string category, string query, CancellationToken ct, int count = 50)
    {
        if (query.Trim().Length >= 2)
            return (await Get($"https://clawhub.ai/api/v1/search?q={Uri.EscapeDataString(query.Trim())}&limit={count}&nonSuspiciousOnly=true", ct)).Get("results").Items().Where(Clean).Select(Skill).ToArray();
        var sort = period switch { "Trending now" => "trending", "Top rated" => "stars", "Newest" => "createdAt", _ => "downloads" };
        var filter = category is "" or "All" ? "" : "&category=" + Uri.EscapeDataString(category);
        var top = (await Get($"https://clawhub.ai/api/v1/skills?sort={sort}&limit={Math.Max(count, 100)}&nonSuspiciousOnly=true{filter}", ct)).Get("items").Items().Select(Skill)
            .DistinctBy(s => s.Id).Take(count).ToList();
        if (filter.Length == 0 && period != "Newest")
            foreach (var tag in MediaTags.Where(t => !top.Any(s => s.Tags.Contains(t))))
            {
                // Search ranks by relevance; take the most-downloaded real match so every creative kind has a slot.
                var found = (await Get($"https://clawhub.ai/api/v1/search?q={Uri.EscapeDataString(tag.ToLowerInvariant())}&limit=10&nonSuspiciousOnly=true", ct)).Get("results").Items().Where(Clean).Select(Skill)
                    .Where(s => s.Tags.Contains(tag)).OrderByDescending(s => s.Count).FirstOrDefault();
                if (found is not null) { if (top.Count >= count) top.RemoveAt(top.Count - 1); top.Add(found); }
            }
        return [.. top];
    }

    /// <summary>The most-used connectors (Smithery), with the official creative servers pinned first.</summary>
    private static (DateTime At, StoreItem[] Rows)? smithery;

    private static async Task<StoreItem[]> SmitheryTop(CancellationToken ct)
    {
        if (smithery is { } cached && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(15)) return cached.Rows;
        var rows = new List<StoreItem>();
        for (var page = 1; page <= 3; page++)
            rows.AddRange((await Get($"https://registry.smithery.ai/servers?pageSize=100&page={page}", ct)).Get("servers").Items()
                .Where(s => s.Get("remote").ValueKind == JsonValueKind.True)
                .Select(s =>
                {
                    var name = s.Str("displayName") ?? s.Str("qualifiedName") ?? "";
                    var about = s.Str("description") ?? "";
                    return new StoreItem("connector", "smithery:" + s.Str("qualifiedName"), name, s.Get("verified").ValueKind == JsonValueKind.True ? "Verified on Smithery" : "Smithery",
                        about.Length > 220 ? about[..220] + "…" : about, s.Get("useCount").Long(), "connector", TagsFor(name + " " + about), s.Str("iconUrl"),
                        Created: DateTimeOffset.TryParse(s.Str("createdAt"), out var at) ? at : default,
                        Page: "https://smithery.ai/server/" + s.Str("qualifiedName"), Details: about.Length > 220 ? about : null);
                }));
        var result = rows.DistinctBy(r => r.Id).ToArray();
        smithery = (DateTime.UtcNow, result);
        return result;
    }

    /// <summary>Hosted servers from the official MCP registry whose name matches; only ones with an https address AgentDeck can connect to.</summary>
    private static async Task<StoreItem[]> RegistrySearch(string query, CancellationToken ct) =>
        (await Get($"https://registry.modelcontextprotocol.io/v0.1/servers?search={Uri.EscapeDataString(query)}&limit=40&version=latest", ct)).Get("servers").Items()
            .Select(e => e.Get("server"))
            .Select(s => (Server: s, Url: s.Get("remotes").Items().Where(r => r.Str("type") == "streamable-http" && r.Get("headers").ValueKind != JsonValueKind.Array)
                .Select(r => r.Str("url")).FirstOrDefault(u => u?.StartsWith("https://") == true && !u.Contains('{'))))
            .Where(x => x.Url is not null)
            .Select(x =>
            {
                var s = x.Server;
                var name = s.Str("title") ?? s.Str("name")!.Split('/')[^1];
                var about = s.Str("description") ?? "";
                return new StoreItem("connector", "registry:" + s.Str("name"), name, "MCP registry · " + s.Str("name")!.Split('/')[0], about, 0, "connector", TagsFor(name + " " + about),
                    s.Get("icons").Items().Select(i => i.Str("src")).FirstOrDefault(u => u?.StartsWith("https://") == true), x.Url, Page: s.Str("websiteUrl"));
            }).ToArray();

    /// <summary>The most-used connectors (Smithery), with the official creative servers pinned first. A search also looks in the official MCP registry.</summary>
    internal static async Task<StoreItem[]> ConnectorsAsync(string period, string query, CancellationToken ct, int count = 50)
    {
        var q = query.Trim();
        IEnumerable<StoreItem> list = await SmitheryTop(ct);
        if (q.Length >= 2)
        {
            bool Hit(StoreItem r) => (r.Name + " " + r.Summary + " " + r.Id).Contains(q, StringComparison.OrdinalIgnoreCase) || r.Tags.Any(t => t.Equals(q, StringComparison.OrdinalIgnoreCase));
            StoreItem[] more;
            try { more = await RegistrySearch(q, ct); }
            catch (InvalidOperationException) { more = []; } // registry down: the Smithery matches still show
            var local = Create.Concat(list.OrderByDescending(r => r.Count)).Where(Hit).ToList();
            return [.. local.Concat(more.Where(m => !local.Any(l => l.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase)))).Take(count)];
        }
        list = period == "Newest" ? list.OrderByDescending(r => r.Created) : list.OrderByDescending(r => r.Count);
        return [.. Create.Concat(list.Take(count - Create.Length))];
    }

    /// <summary>The MCP URL for a Smithery connector, read from its registry entry.</summary>
    internal static async Task<string> McpUrlAsync(StoreItem item, CancellationToken ct) =>
        item.McpUrl ?? (await Get("https://registry.smithery.ai/servers/" + item.Id["smithery:".Length..], ct)).Str("deploymentUrl")
        ?? throw new InvalidOperationException($"{item.Name} has no hosted MCP address.");

    internal static string ConnectorId(StoreItem item) => new(item.Name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());

    /// <summary>True when a creative connector that covers this kind of job ("video generation", "music generation", "3D generation") is switched on.</summary>
    internal static bool Connected(string kind)
    {
        var tag = kind.StartsWith("video") ? "Video" : kind.StartsWith("music") ? "Music" : "3D";
        return Create.Where(c => c.Tags.Contains(tag)).Any(c => Connectors.Active.Any(a => a.Id == ConnectorId(c)));
    }

    internal static string SkillFolder(string root, StoreItem item) => Path.Combine(root, item.Id.Split('/')[^1]);

    /// <summary>Where installed skills go: the shared folder Codex reads, Claude Code's, and this PC's Hermes when it is installed.</summary>
    internal static string[] SkillRoots()
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var hermes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hermes", "skills");
        return new[] { Path.Combine(user, ".agents", "skills"), Path.Combine(user, ".claude", "skills"), Directory.Exists(hermes) ? hermes : null }.OfType<string>().ToArray();
    }

    /// <summary>Downloads a skill's ZIP from ClawHub and unpacks it into every skill folder. Rejects paths that escape the folder and oversized archives.</summary>
    internal static async Task<string> InstallSkillAsync(StoreItem item, string[] roots, CancellationToken ct, HttpMessageInvoker? client = null)
    {
        var (owner, slug) = (item.Id.Split('/')[0], item.Id.Split('/')[^1]);
        if (!Regex.IsMatch(slug, @"^[a-z0-9][a-z0-9._-]{0,80}$", RegexOptions.IgnoreCase)) throw new InvalidOperationException("That skill has an unsafe name.");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://clawhub.ai/api/v1/download?slug={Uri.EscapeDataString(slug)}&owner={Uri.EscapeDataString(owner)}");
        using var response = await (client ?? http).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"ClawHub did not send {item.Name} ({(int)response.StatusCode}).");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length > 8 * 1024 * 1024) throw new InvalidOperationException($"{item.Name} is larger than 8 MB; not installed.");
        using var zip = new ZipArchive(new MemoryStream(bytes));
        if (zip.Entries.Sum(e => e.Length) > 32L * 1024 * 1024 || zip.Entries.Count > 500) throw new InvalidOperationException($"{item.Name} unpacks too large; not installed.");
        if (!zip.Entries.Any(e => e.Name.Equals("SKILL.md", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException($"{item.Name} has no SKILL.md; not installed.");
        // Check every path before writing anything, so a bad archive leaves nothing behind.
        var files = roots.SelectMany(root =>
        {
            var target = Path.GetFullPath(SkillFolder(root, item)) + Path.DirectorySeparatorChar;
            return zip.Entries.Where(e => e.Name.Length > 0).Select(e => (Entry: e, Path: Path.GetFullPath(Path.Combine(target, e.FullName)), Target: target));
        }).ToArray();
        if (files.Any(f => !f.Path.StartsWith(f.Target, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException($"{item.Name} tried to write outside its folder; not installed.");
        foreach (var (entry, path, _) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
        }
        return roots[0];
    }
}
