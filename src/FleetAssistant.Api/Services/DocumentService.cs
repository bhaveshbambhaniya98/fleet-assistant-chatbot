using System.Text;
using System.Text.Json;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace FleetAssistant.Api.Services;

public class DocumentService(
    FleetDbContext db,
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    EmbeddingSearchService search,
    IOptions<RagOptions> ragOptions,
    TimeProvider time,
    ILogger<DocumentService> logger)
{
    public async Task<DocumentUploadResult> UploadAsync(int userId, string fileName, string contentType, Stream content, CancellationToken ct)
    {
        fileName = Path.GetFileName(fileName);
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var isPdf = Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        var text = isPdf ? ExtractPdfText(new MemoryStream(bytes)) : Encoding.UTF8.GetString(bytes);

        var opts = ragOptions.Value;
        var chunks = TextChunker.Chunk(text, opts.ChunkSizeWords, opts.ChunkOverlapWords);
        if (chunks.Count == 0)
            throw new ValidationException([new ValidationFailure("file", "No text could be extracted from the file.")]);

        GeneratedEmbeddings<Embedding<float>> vectors;
        try
        {
            vectors = await embeddings.GenerateAsync(chunks.Select(c => opts.DocumentPrefix + c), cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Embedding generation failed for {FileName}", fileName);
            throw new AiUnavailableException(ex);
        }

        var document = new Document
        {
            FileName = fileName,
            // Derived from the (validated) extension rather than trusting the browser's value, so a file
            // is never served back with a type the browser would run, such as text/html.
            ContentType = isPdf ? "application/pdf" : "text/plain; charset=utf-8",
            Content = bytes,
            UploadedByUserId = userId,
            UploadedAt = time.GetUtcNow().UtcDateTime,
            ChunkCount = chunks.Count,
            Chunks = chunks.Select((c, i) => new DocumentChunk
            {
                ChunkIndex = i,
                Text = c,
                Embedding = JsonSerializer.Serialize(vectors[i].Vector.ToArray()),
            }).ToList(),
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);
        search.InvalidateCache();
        logger.LogInformation("User {UserId} uploaded {FileName}: {Chunks} chunks", userId, fileName, chunks.Count);
        return new DocumentUploadResult(document.Id, document.FileName, document.ChunkCount);
    }

    public async Task<List<DocumentDto>> ListAsync(CancellationToken ct) =>
        await db.Documents.AsNoTracking()
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new DocumentDto(d.Id, d.FileName, d.UploadedAt, d.ChunkCount))
            .ToListAsync(ct);

    public async Task<DocumentFile> GetFileAsync(int id, CancellationToken ct)
    {
        var file = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new { d.FileName, d.ContentType, d.Content })
            .FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Document not found.");
        if (file.Content is null)
            throw new NotFoundException("The original file was not kept for this document. Upload it again to view it.");
        return new DocumentFile(file.FileName, file.ContentType, file.Content);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var document = await db.Documents.FirstOrDefaultAsync(d => d.Id == id, ct)
                       ?? throw new NotFoundException("Document not found.");
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct);
        search.InvalidateCache();
    }

    public static string ExtractPdfText(Stream content)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            return string.Join("\n\n", pdf.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ValidationException([new ValidationFailure("file", "The PDF could not be read.")]);
        }
    }
}
