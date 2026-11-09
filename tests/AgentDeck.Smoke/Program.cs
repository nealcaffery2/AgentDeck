using System.IO;
using AgentDeck;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct = timeout.Token;
        var directory = Path.Combine(Path.GetTempPath(), "AgentDeck-smoke", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var db = Path.Combine(directory, "test.db");
        using (var store = new DeckStore(db))
            store.Save("settings", new Settings(Mode: "Local-first"));
        using (var store = new DeckStore(db))
            Require(store.Load("settings", new Settings()).Mode == "Local-first", "SQLite settings persist after reopening");
        Require(TextSafety.Clean("password=example-secret") == "password=[redacted]", "Basic secret redaction");

        var repo = Path.Combine(directory, "repo");
        Directory.CreateDirectory(repo);
        var file = Path.Combine(repo, "test.txt");
        await File.WriteAllTextAsync(file, "tracked", ct);
        Require(ProjectFiles.VerifyTextFile(repo, file) == file, "Project text file accepted");
        Denied(() => ProjectFiles.VerifyTextFile(repo, Path.Combine(directory, "outside.txt")), "Outside-project path blocked");
        var privateFile = Path.Combine(repo, ".env");
        await File.WriteAllTextAsync(privateFile, "password=example-secret", ct);
        Denied(() => ProjectFiles.VerifyTextFile(repo, privateFile), "Private project file blocked");

        var skill = Path.Combine(repo, ".agents", "skills", "sample");
        Directory.CreateDirectory(skill);
        await File.WriteAllTextAsync(Path.Combine(skill, "SKILL.md"), "---\nname: sample\ndescription: Example portable skill.\n---\nUse a compact answer.\n", ct);
        Directory.CreateDirectory(Path.Combine(repo, ".claude", "skills", "invalid"));
        await File.WriteAllTextAsync(Path.Combine(repo, ".claude", "skills", "invalid", "SKILL.md"), "Invalid", ct);
        var skills = CapabilityRegistry.Discover(repo);
        Require(skills.Any(s => s.Ecosystem.EndsWith(" user") && s.Kind == "Skill"), "Installed skills discovered");
        Require(skills.Any(s => s.Name == "invalid" && s.Compatibility == "Unsupported"), "Invalid skill identified");
        Require(CapabilityRegistry.Instructions(skills.Single(s => s.Name == "sample" && s.Ecosystem == "Shared project")).Contains("Use a compact answer."),
            "Portable project skill loaded");
        Require(skills.Where(s => s.Kind == "Plugin").All(s => !s.Portable), "Provider plugin records are discovery-only");
        Console.WriteLine($"Discovered {skills.Length} capabilities ({skills.Count(s => s.Kind == "Plugin")} plugin entries).");

        var available = new Roster(true, true, [new LocalModel("smoke-local", ["completion"])]);
        var both = new Settings(ClaudePaused: false);
        var now = DateTimeOffset.Now;
        Require(Coordinator.Route(both, available, [], false, true, false, now).Agent == Agent.Ollama, "Simple request routes locally");
        Require(Coordinator.Route(both, available, [new Assignment(now, Agent.Codex, 2, true, null, null)], false, false, false, now).Agent
            == Agent.Claude, "Balanced routing gives Claude the next eligible assignment");
        Require(Coordinator.Route(both, available, [], true, false, false, now).Agent == Agent.Codex, "Vision route selects a compatible provider");

        await Git(repo, ct, "init", "-b", "main");
        await Git(repo, ct, "add", "test.txt");
        await Git(repo, ct, "-c", "user.name=AgentDeck Smoke", "-c", "user.email=smoke@example.invalid", "-c", "commit.gpgSign=false",
            "commit", "-m", "fixture");
        var worktree = await GitWorkspace.CreateAsync(repo, "main", Path.Combine(directory, "worktrees"), ct);
        await File.WriteAllTextAsync(Path.Combine(worktree, "test.txt"), "isolated", ct);
        Require(await File.ReadAllTextAsync(file, ct) == "tracked", "Worktree changes leave main checkout untouched");
        Require((await GitWorkspace.ReviewAsync(worktree, ct)).Contains("+isolated"), "Git review includes worktree diff");

        var runLocal = args.Contains("--local");
        var workflow = args.Contains("--workflow");
        var models = runLocal || workflow ? await OllamaClient.DiscoverAsync(ct) : [];
        if (models.Length > 0)
            Console.WriteLine($"{models.Length} local models with metadata; {models.Count(m => m.Vision)} advertise vision.");
        if (runLocal)
        {
            var model = models.First(m => m.Name == "qwen3.5:9b");
            var result = await OllamaClient.RunAsync(model, "Reply with only the word MINT.", [], _ => { }, ct);
            Require(result.Text.Trim().Trim('.') == "MINT", $"Actual Ollama response ({result.InputTokens}/{result.OutputTokens} input/output tokens)");
        }
        if (args.Contains("--codex"))
        {
            using var codex = new CodexClient(directory);
            var plan = await codex.InitializeAsync(ct);
            Console.WriteLine($"Codex account type: ChatGPT ({plan}).");
            var limits = await codex.GetLimitsAsync(ct);
            Console.WriteLine($"Codex limits: {limits.Display}.");
            var result = await codex.RunAsync("Reply with only the word MINT.", [], null, _ => { }, ct);
            Require(result.Text.Trim().Trim('.') == "MINT", $"Actual Codex response ({result.InputTokens}/{result.OutputTokens} input/output tokens)");
        }
        if (workflow)
        {
            var local = models.First(m => m.Name == "qwen3.5:9b" && m.Vision);
            var events = new List<RunEvent>();
            var assignments = new List<Assignment>();
            var reviewSkill = CapabilityRegistry.Instructions(skills.Single(s => s.Name == "concise-review"));
            await Coordinator.RunAsync(directory, (Agent.Codex, local),
                "Write a concise review of a build with one unused variable warning. Use the selected skill.\n\n" + reviewSkill,
                [], true, item => { if (item.Final) events.Add(item); }, assignments.Add, ct);
            var worker = events.FirstOrDefault(e => e.Agent == Agent.Ollama && e.Output is not null);
            Require(assignments.Any(a => a.Agent == Agent.Codex && a.Succeeded) && worker is not null, "Codex handoff executed by Ollama");
            Require(worker!.Output!.Contains("Finding", StringComparison.OrdinalIgnoreCase) &&
                worker.Output.Contains("Next step", StringComparison.OrdinalIgnoreCase), "Selected portable skill shaped the delegated answer");

            var imagePath = Path.Combine(directory, "vision.png");
            CreateImage(imagePath);
            var attachment = Media.Import(imagePath, directory);
            Require(attachment is { IsImage: true, Width: 96, Height: 96 }, "PNG attachment imported with dimensions");
            var vision = await OllamaClient.RunAsync(local, "What color fills most of the image? Answer in one word.", [attachment], _ => { }, ct);
            Require(vision.Text.Contains("red", StringComparison.OrdinalIgnoreCase), "Local vision model inspected the actual attached PNG");
        }
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(TextSafety.Clean(ex.Message));
        return 1;
    }
}

static void CreateImage(string path)
{
    var pixels = Enumerable.Range(0, 96 * 96).SelectMany(_ => new byte[] { 0, 0, 255, 255 }).ToArray();
    var image = System.Windows.Media.Imaging.BitmapSource.Create(96, 96, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 96 * 4);
    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
    using var stream = File.Create(path);
    encoder.Save(stream);
}

static async Task Git(string cwd, CancellationToken ct, params string[] args)
{
    using var process = new ProviderProcess("git", cwd, args);
    await process.ReadAllAsync(ct);
    if (await process.ExitAsync(ct) != 0)
        throw await process.FailureAsync("Git smoke fixture", ct);
}

static void Denied(Action operation, string check)
{
    try { operation(); }
    catch (UnauthorizedAccessException) { Require(true, check); return; }
    Require(false, check);
}

static void Require(bool condition, string check)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {check}");
    Console.WriteLine($"PASS: {check}");
}
