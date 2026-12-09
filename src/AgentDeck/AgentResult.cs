namespace AgentDeck;

internal sealed record AgentResult(string Text, int? InputTokens, int? OutputTokens, string? ModelId = null);
