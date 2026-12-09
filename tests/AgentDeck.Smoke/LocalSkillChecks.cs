using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgentDeck;

internal static class LocalSkillChecks
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "AgentDeck-local-skills", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var definitions = new List<object>();
        Add("qwen-review", ["review"], "Report a concrete defect with an exact source quote.");
        Add("qwen-python", ["python"], "Prefer standard-library Python and explicit exceptions.");
        Add("qwen-design", ["design"], "Preserve the explicitly chosen palette.");
        Save();
        Require(LocalSkills.Select("Review this Python function", root).Select(x => x.Name).ToHashSet()
            .SetEquals(["qwen-review", "qwen-python"]), "Local skills match task terms");
        Require(LocalSkills.Select("Return exactly OK", root).Length == 0, "Unrelated exact-output task gets no skill context");
        Require(LocalSkills.Select("Explain this\n\nFile notes.txt:\nreview python design", root).Length == 0,
            "Attached source does not choose unrelated skills");
        var augmented = LocalSkills.Augment("Review this Python function; output only JSON", root);
        Require(augmented.Contains("output only JSON") && augmented.Contains("exact source quote") && augmented.Contains("requested output format"),
            "Selected guidance preserves task and output constraints");
        File.AppendAllText(Path.Combine(root, "qwen-review", "SKILL.md"), "\nChanged after approval.");
        Require(LocalSkills.Select("review", root).Length == 0, "Changed skill bytes are not loaded");
        File.WriteAllText(Path.Combine(root, "catalog.json"), "not JSON");
        Require(LocalSkills.Augment("review", root) == "review", "Malformed local catalog leaves normal work available");
        Require(LocalSkills.Augment("review", Path.Combine(root, "missing")) == "review", "Missing library preserves normal prompt");
        Require(LocalSkills.Augment("review " + new string('x', 22000), root).Length == 22007,
            "Large existing prompts get no additional skill context");
        definitions.Clear();
        definitions.Add(new { name = "../escape", description = "Invalid", keywords = new[] { "review" }, sha256 = "bad" });
        Save();
        Require(LocalSkills.Select("review", root).Length == 0, "Catalog cannot traverse outside skill root");
        definitions.Clear();
        var windowsFile = Path.Combine(root, "qwen-review", "SKILL.md");
        File.WriteAllText(windowsFile, "---\r\nname: qwen-review\r\ndescription: Windows fixture.\r\n---\r\n\r\nUse source evidence.\r\n");
        definitions.Add(new { name = "qwen-review", description = "Windows fixture", keywords = new[] { "review" },
            sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(windowsFile))) });
        Save();
        Require(LocalSkills.Select("review", root).Single().Name == "qwen-review", "Skill hashes use actual Windows file bytes before newline normalization");

        void Add(string name, string[] keywords, string body)
        {
            var folder = Path.Combine(root, name);
            Directory.CreateDirectory(folder);
            var text = $"---\nname: {name}\ndescription: Test local skill.\n---\n\n{body}\n";
            File.WriteAllText(Path.Combine(folder, "SKILL.md"), text, new UTF8Encoding(false));
            definitions.Add(new { name, description = "Test local skill", keywords, sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))) });
        }
        void Save() => File.WriteAllText(Path.Combine(root, "catalog.json"), JsonSerializer.Serialize(new { version = 1, skills = definitions }));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
