using System.Text;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using FleetAssistant.Api.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace FleetAssistant.Tests;

public class DocumentTests
{
    private readonly FleetDbContext _db = new(new DbContextOptionsBuilder<FleetDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeEmbeddingGenerator _embeddings = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly RagOptions _rag = new() { ChunkSizeWords = 20, ChunkOverlapWords = 5, TopK = 2, MinSimilarity = 0.3 };
    private readonly DocumentSourceCollector _sources = new();
    private readonly int _adminId;

    public DocumentTests()
    {
        var admin = new User { Name = "Admin", Email = "admin@x", PasswordHash = "h", Role = Roles.Admin };
        _db.Users.Add(admin);
        _db.SaveChanges();
        _adminId = admin.Id;
    }

    private EmbeddingSearchService Search() => new(_db, _embeddings, _cache, MsOptions.Create(_rag));
    private DocumentService Documents() => new(_db, _embeddings, Search(), MsOptions.Create(_rag), TimeProvider.System, NullLogger<DocumentService>.Instance);
    private DocumentTools Tools() => new(Search(), _sources, NullLogger<DocumentTools>.Instance);

    private Task Upload(string name, string text) =>
        Documents().UploadAsync(_adminId, name, "text/plain", new MemoryStream(Encoding.UTF8.GetBytes(text)), CancellationToken.None);

    [Fact]
    public async Task Upload_StoresChunksWithEmbeddings()
    {
        var text = string.Join(' ', Enumerable.Repeat("Drivers must fill diesel only at an approved pump.", 5));
        await Upload("Fuel Policy.txt", text);

        var doc = await _db.Documents.Include(d => d.Chunks).SingleAsync();
        Assert.Equal("Fuel Policy.txt", doc.FileName);
        Assert.Equal(doc.Chunks.Count, doc.ChunkCount);
        Assert.True(doc.ChunkCount > 1);
        Assert.All(doc.Chunks, c => Assert.StartsWith("[", c.Embedding));
    }

    [Fact]
    public async Task Upload_EmptyText_IsRejected()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Upload("empty.txt", "   \n "));
        Assert.Empty(_db.Documents);
    }

    [Fact]
    public async Task SearchDocuments_ReturnsRelevantChunks_AndRecordsSource()
    {
        await Upload("Fuel Policy.txt", "Diesel must be filled at an approved pump. Non-approved pump receipts are not reimbursed.");
        await Upload("Driver Rules.txt", "A driver must rest for 30 minutes after every 4 hours. Keep to the speed limit.");

        var result = await Tools().SearchDocuments("filling diesel at a non-approved pump");

        var hits = Assert.IsType<List<DocumentTools.DocumentHit>>(result);
        Assert.Equal("Fuel Policy.txt", hits[0].DocumentName);
        Assert.Equal(["Fuel Policy.txt"], _sources.Names);
    }

    [Fact]
    public async Task SearchDocuments_NothingRelevant_SaysSo()
    {
        await Upload("Fuel Policy.txt", "Diesel must be filled at an approved pump.");

        var result = await Tools().SearchDocuments("annual leave policy");

        Assert.Contains("No relevant passages", result.ToString());
        Assert.Empty(_sources.Names);
    }

    [Fact]
    public async Task Delete_RemovesDocumentAndRefreshesSearchCache()
    {
        await Upload("Fuel Policy.txt", "Diesel must be filled at an approved pump.");
        Assert.IsType<List<DocumentTools.DocumentHit>>(await Tools().SearchDocuments("approved pump")); // fills the cache

        await Documents().DeleteAsync((await _db.Documents.SingleAsync()).Id, CancellationToken.None);

        Assert.Contains("No relevant passages", (await Tools().SearchDocuments("approved pump")).ToString());
    }

    [Fact]
    public async Task GetFile_ReturnsOriginalBytesWithSafeContentType()
    {
        await Upload("Driver Rules.txt", "Rest for 30 minutes after 4 hours.");

        var file = await Documents().GetFileAsync((await _db.Documents.SingleAsync()).Id, CancellationToken.None);

        Assert.Equal("Driver Rules.txt", file.FileName);
        Assert.Equal("text/plain; charset=utf-8", file.ContentType);
        Assert.Equal("Rest for 30 minutes after 4 hours.", Encoding.UTF8.GetString(file.Content));
    }

    [Fact]
    public async Task GetFile_DocumentWithoutStoredFile_ThrowsNotFound()
    {
        _db.Documents.Add(new Document { FileName = "old.txt", ContentType = "text/plain", UploadedByUserId = _adminId });
        await _db.SaveChangesAsync();

        var id = (await _db.Documents.SingleAsync()).Id;
        await Assert.ThrowsAsync<NotFoundException>(() => Documents().GetFileAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task Delete_Unknown_ThrowsNotFound() =>
        await Assert.ThrowsAsync<NotFoundException>(() => Documents().DeleteAsync(999, CancellationToken.None));

    [Fact]
    public void ExtractPdfText_ReadsText()
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        page.AddText("Use approved pumps only.", 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        using var stream = new MemoryStream(builder.Build());

        Assert.Contains("Use approved pumps only.", DocumentService.ExtractPdfText(stream));
    }

    [Fact]
    public void ExtractPdfText_NotAPdf_IsAValidationError() =>
        Assert.Throws<ValidationException>(() => DocumentService.ExtractPdfText(new MemoryStream("not a pdf"u8.ToArray())));
}
