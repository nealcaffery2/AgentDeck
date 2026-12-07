namespace AgentDeck;

internal sealed record Project(string Id, string Name, string? Root, string Profile, string? Validation = null);
internal sealed record Attachment(string Name, string Path, long Bytes, int Width, int Height)
{
    public bool IsImage => Width > 0 && Height > 0;
    public string Detail => IsImage ? $"{Width} × {Height} px" : $"{Bytes:N0} bytes";
}
internal sealed record Entry(string Author, string Text, Attachment[] Attachments);
internal sealed record Settings(bool ClaudePaused = true, bool CodexPaused = false, string Mode = "Automatic balanced",
    string? LocalModel = null, bool SetupComplete = false, bool LocalPaused = false, Agent ManualAgent = Agent.Codex, bool ClaudeCreditsOff = false, string PermissionMode = "Ask", int ObjectiveConcurrency = 2);
