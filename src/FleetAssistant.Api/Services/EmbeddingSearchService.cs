using System.Text.Json;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FleetAssistant.Api.Services;

public record ChunkMatch(string DocumentName, int ChunkIndex, string Text, double Score);

/// <summary>
/// Semantic search over document chunks. Embeddings are stored in MySQL as JSON and all of them are
/// cached in memory; similarity is computed in C#. That is fine for a few thousand chunks. At larger
/// scale a vector database (Qdrant, Azure AI Search, or MySQL HeatWave vector features) would replace
/// this class.
/// </summary>
public class EmbeddingSearchService(
    FleetDbContext db,
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    IMemoryCache cache,
    IOptions<RagOptions> ragOptions)
{
    private const string CacheKey = "rag:chunks";

    private record CachedChunk(string DocumentName, int ChunkIndex, string Text, float[] Vector);

    public async Task<List<ChunkMatch>> SearchAsync(string query, CancellationToken ct)
    {
        var opts = ragOptions.Value;
        if (string.IsNullOrWhiteSpace(query)) return [];
        var chunks = await GetChunksAsync(ct);
        if (chunks.Count == 0) return [];

        var queryVector = (await embeddings.GenerateAsync([opts.QueryPrefix + query.Trim()], cancellationToken: ct))[0].Vector;
        return chunks
            .Select(c => new ChunkMatch(c.DocumentName, c.ChunkIndex, c.Text, VectorMath.CosineSimilarity(queryVector.Span, c.Vector)))
            .Where(m => m.Score >= opts.MinSimilarity)
            .OrderByDescending(m => m.Score)
            .Take(opts.TopK)
            .ToList();
    }

    /// <summary>Call after any upload or delete.</summary>
    public void InvalidateCache() => cache.Remove(CacheKey);

    private async Task<List<CachedChunk>> GetChunksAsync(CancellationToken ct) =>
        (await cache.GetOrCreateAsync(CacheKey, async _ =>
        {
            var rows = await db.DocumentChunks.AsNoTracking()
                .Select(c => new { c.Document!.FileName, c.ChunkIndex, c.Text, c.Embedding })
                .ToListAsync(ct);
            return rows.Select(r => new CachedChunk(r.FileName, r.ChunkIndex, r.Text,
                JsonSerializer.Deserialize<float[]>(r.Embedding)!)).ToList();
        }))!;
}
