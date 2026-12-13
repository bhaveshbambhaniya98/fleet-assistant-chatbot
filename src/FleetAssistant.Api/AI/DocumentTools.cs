using System.ComponentModel;
using FleetAssistant.Api.Services;
using Microsoft.Extensions.AI;

namespace FleetAssistant.Api.AI;

/// <summary>Collects the document names SearchDocuments returned during one chat request.</summary>
public class DocumentSourceCollector
{
    private readonly List<string> _names = [];
    public void Add(IEnumerable<string> names)
    {
        foreach (var n in names) if (!_names.Contains(n)) _names.Add(n);
    }
    public string[] Names => [.. _names];
}

public class DocumentTools(EmbeddingSearchService search, DocumentSourceCollector sources, ILogger<DocumentTools> logger)
{
    public record DocumentHit(string DocumentName, int ChunkIndex, string Text, double Score);

    public AIFunction AsAIFunction() => AIFunctionFactory.Create(SearchDocuments);

    [Description("Searches the company's uploaded documents (policies, rules, procedures) and returns the most relevant passages. Use it for any policy or document question.")]
    public async Task<object> SearchDocuments(
        [Description("What to look for, in plain words, e.g. 'filling diesel at non-approved pumps'")] string query,
        CancellationToken ct = default)
    {
        try
        {
            var matches = await search.SearchAsync(query, ct);
            sources.Add(matches.Select(m => m.DocumentName));
            if (matches.Count == 0)
                return new { result = "No relevant passages were found in the uploaded documents." };
            return matches.Select(m => new DocumentHit(m.DocumentName, m.ChunkIndex, m.Text, Math.Round(m.Score, 3))).ToList();
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "SearchDocuments failed");
            return new FleetTools.ToolError("Could not search the documents.");
        }
    }
}
