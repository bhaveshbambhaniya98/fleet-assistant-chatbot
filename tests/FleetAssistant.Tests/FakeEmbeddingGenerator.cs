using Microsoft.Extensions.AI;

namespace FleetAssistant.Tests;

/// <summary>
/// Deterministic test embeddings: one dimension per keyword, so texts sharing keywords are similar.
/// </summary>
public sealed class FakeEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public static readonly string[] Keywords = ["pump", "diesel", "approved", "driver", "speed", "rest", "leave"];
    public List<string> Inputs { get; } = [];

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = values.ToList();
        Inputs.AddRange(list);
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(list.Select(v =>
            new Embedding<float>(Keywords.Select(k => v.Contains(k, StringComparison.OrdinalIgnoreCase) ? 1f : 0f).ToArray()))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
