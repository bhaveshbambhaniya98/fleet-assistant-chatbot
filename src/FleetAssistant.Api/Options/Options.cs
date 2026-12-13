namespace FleetAssistant.Api.Options;

public class AiOptions
{
    public const string Section = "AI";
    public string Provider { get; set; } = "OpenAI";
    /// <summary>Used when Provider is "Ollama": its OpenAI-compatible endpoint.</summary>
    public string Endpoint { get; set; } = "http://localhost:11434/v1";
    public bool IsOllama => string.Equals(Provider, "Ollama", StringComparison.OrdinalIgnoreCase);
    public string ChatModel { get; set; } = "";
    public string EmbeddingModel { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int MaxHistoryMessages { get; set; } = 20;
    public int RequestTimeoutSeconds { get; set; } = 60;
    /// <summary>The report agent makes several tool calls and writes a long answer, so it gets its own timeout.</summary>
    public int ReportTimeoutSeconds { get; set; } = 600;
}

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";
    public string SigningKey { get; set; } = "";
    public int ExpiryMinutes { get; set; } = 60;
}

public class RagOptions
{
    public const string Section = "Rag";
    public int ChunkSizeWords { get; set; } = 600;
    public int ChunkOverlapWords { get; set; } = 80;
    public int TopK { get; set; } = 3;
    public double MinSimilarity { get; set; } = 0.3;
    /// <summary>Text put before a search query before embedding (some models, e.g. nomic-embed-text, expect "search_query: ").</summary>
    public string QueryPrefix { get; set; } = "";
    /// <summary>Text put before each chunk before embedding (e.g. "search_document: ").</summary>
    public string DocumentPrefix { get; set; } = "";
}
