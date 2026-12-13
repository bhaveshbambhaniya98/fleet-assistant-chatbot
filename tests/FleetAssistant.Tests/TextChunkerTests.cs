using FleetAssistant.Api.AI;

namespace FleetAssistant.Tests;

public class TextChunkerTests
{
    private static string Words(int n) => string.Join(' ', Enumerable.Range(1, n).Select(i => $"w{i}"));

    [Fact]
    public void Chunks_RespectSizeAndOverlap()
    {
        var chunks = TextChunker.Chunk(Words(25), chunkSizeWords: 10, overlapWords: 3);

        Assert.Equal(["w1 w2 w3 w4 w5 w6 w7 w8 w9 w10", "w8 w9 w10 w11 w12 w13 w14 w15 w16 w17",
                      "w15 w16 w17 w18 w19 w20 w21 w22 w23 w24", "w22 w23 w24 w25"], chunks);
        Assert.All(chunks, c => Assert.True(c.Split(' ').Length <= 10));
    }

    [Fact]
    public void ShortText_IsOneChunk()
    {
        Assert.Equal(["only a few words"], TextChunker.Chunk("  only a few\n\twords ", 600, 80));
    }

    [Fact]
    public void ExactMultiple_HasNoTrailingDuplicateOrEmptyChunk()
    {
        var chunks = TextChunker.Chunk(Words(10), 10, 3);
        Assert.Single(chunks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t ")]
    [InlineData(null)]
    public void EmptyText_GivesNoChunks(string? text) => Assert.Empty(TextChunker.Chunk(text!, 600, 80));

    [Fact]
    public void NoChunkIsEmpty()
    {
        Assert.All(TextChunker.Chunk("a  b\n\n c   d e f g", 3, 1), c => Assert.False(string.IsNullOrWhiteSpace(c)));
    }

    [Fact]
    public void OverlapNotSmallerThanSize_Throws() =>
        Assert.Throws<ArgumentException>(() => TextChunker.Chunk("a b c", 3, 3));
}
