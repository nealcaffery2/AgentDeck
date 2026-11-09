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
        if (args.Contains("--local"))
        {
            var models = await OllamaClient.DiscoverAsync(ct);
            Console.WriteLine($"{models.Length} local models with metadata; {models.Count(m => m.Vision)} advertise vision.");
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
            Console.WriteLine($"Codex limits: {limits ?? "unavailable"}.");
            var result = await codex.RunAsync("Reply with only the word MINT.", [], null, _ => { }, ct);
            Require(result.Text.Trim().Trim('.') == "MINT", $"Actual Codex response ({result.InputTokens}/{result.OutputTokens} input/output tokens)");
        }
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(TextSafety.Clean(ex.Message));
        return 1;
    }
}

static void Require(bool condition, string check)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {check}");
    Console.WriteLine($"PASS: {check}");
}
