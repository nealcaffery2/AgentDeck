namespace AgentDeck;

/// <summary>A model served by an OpenAI-compatible server on this PC (LM Studio, Lemonade, llama.cpp's llama-server).</summary>
// Key is set only for a hosted API (Venice or OpenRouter); local servers never carry one.
internal sealed record OpenAiServer(string Profile, Uri Base, string Model, [property: System.Text.Json.Serialization.JsonIgnore] string? Key = null)
{
    public override string ToString() => $"{Profile} {Base} {Model}";
}

internal sealed record LocalModel(string Name, string[] Capabilities, string? Family = null, string Source = "local", string Device = "This computer", long Bytes = 0, double Parameters = 0, int ContextTokens = 0, bool Loaded = false, double LatencyMs = 0)
{
    public string Id => Source == "local" ? Name : Source + "::" + Name;
    /// <summary>Set for a .gguf file run by AgentDeck's own llama.cpp runtime, with no Ollama involved.</summary>
    public string? GgufPath { get; init; }
    /// <summary>Ollama's content digest for this tag; a new digest means a different build of the model.</summary>
    public string? Digest { get; init; }
    internal int ResidentContext { get; init; }
    internal long ResidentVram { get; init; }
    /// <summary>The model's own shape, for ModelMemory: cache bytes per token and number of layers. 0 when it does not say.</summary>
    internal long KvBytesPerToken { get; init; }
    internal int Layers { get; init; }
    internal long SampledAt { get; init; }
    /// <summary>Set for a model served by an OpenAI-compatible server on this PC (LocalServers).</summary>
    public OpenAiServer? Server { get; init; }
    /// <summary>List price of a paid API model in USD per million tokens, blended 3 input to 1 output. Null when unknown.</summary>
    public double? UsdPerMillion { get; init; }
    /// <summary>False for the plain GGUF runtime and local servers, which have no Ollama tool calling or model management.</summary>
    public bool ViaOllama => GgufPath is null && Server is null;
    public string Label => Source == "local" ? Name : Name + " @ " + Device;
    public bool Vision => Capabilities.Contains("vision");
    public bool Completion => Capabilities.Contains("completion");
    // Imported Gemma 4 GGUFs can accept think=false without advertising thinking.
    public bool CanDisableThinking => Capabilities.Contains("thinking") || Family == "gemma4";
    public override string ToString() => $"{Name}  ·  {string.Join(", ", Capabilities)}";
}
