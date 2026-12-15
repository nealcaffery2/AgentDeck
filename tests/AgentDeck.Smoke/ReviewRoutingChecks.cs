using System.Text.Json;
using AgentDeck;

/// <summary>Review fixes on routing: documents reach the local tool loop, document photos are not image jobs, Jev privacy fails closed.</summary>
internal static class ReviewRoutingChecks
{
    public static Task RunAsync()
    {
        TaskNeeds Needs(string prompt) => TaskNeeds.Analyze(prompt, null, false);
        var settings = new Settings();
        var plain = new LocalModel("plain", ["completion"], Parameters: 8);
        var tooled = new LocalModel("tooled", ["completion", "tools"], Parameters: 8);

        foreach (var ask in new[] { "give me a PDF of my meeting notes", "save this as a pdf", "put this in a spreadsheet" })
        {
            var n = Needs(ask);
            // Coordinator runs the local tool loop only when Needs.Tools is set, and document_create is offered only inside it.
            Require(n is { CodeRun: true, Tools: true } && WorkspaceSession.Names(n, null).Contains("document_create"), "A document request reaches the tool loop with document_create: " + ask);
            Require(CapabilityRouter.Exclusion(plain, settings, n) == "missing execution tools" && CapabilityRouter.Exclusion(tooled, settings, n) is null, "A document request goes to a local model that can call tools: " + ask);
        }
        foreach (var ask in new[] { "what is the capital of France?", "explain how recursion works", "write a short poem about the sea" })
            Require(Needs(ask) is { Tools: false, CodeRun: false, Primary: "text" }, "A plain question stays on the text path: " + ask);

        foreach (var ask in new[] { "create a PDF report with a photo of each house", "make a Word document with our logo and a banner" })
            Require(Needs(ask) is { ImageGeneration: false, CodeRun: true }, "A picture inside a document is not an image job: " + ask);
        foreach (var ask in new[] { "generate an image of a red barn and put it in a PDF", "make a picture of the team for the Word doc" })
            Require(Needs(ask) is { ImageGeneration: true, CodeRun: true }, "An explicit image ask in a document request still generates: " + ask);
        Require(Needs("make a poster for my garage sale").ImageGeneration, "An image request with no document is unchanged");

        var privacy = new Settings(Mode: Smart.SmartMode, JevRouting: true, JevPrivacy: true);
        var silent = JsonDocument.Parse("{\"answers\":{\"difficulty\":{\"type\":\"score\",\"score\":1}}}").RootElement;
        var clear = JsonDocument.Parse("{\"answers\":{\"private\":{\"type\":\"noul\",\"noul\":0.1}}}").RootElement;
        Require(Smart.ParseFlags(silent, privacy).Private && !Smart.ParseFlags(clear, privacy).Private, "A missing private answer counts as private; a clear no does not");
        Require(!Smart.ParseFlags(silent, privacy with { JevPrivacy = false }).Private, "With the privacy switch off nothing is flagged");

        Require(Markdown.CodeLines("[code 99999999999]\n[code 1]\n[code 3]", 2).SetEquals([1]), "A huge or out-of-range code placeholder is ignored, not a crash");
        return Task.CompletedTask;
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
