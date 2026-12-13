namespace FleetAssistant.Api.AI;

/// <summary>Splits text into overlapping chunks of whole words.</summary>
public static class TextChunker
{
    public static List<string> Chunk(string text, int chunkSizeWords, int overlapWords)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSizeWords, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapWords);
        if (overlapWords >= chunkSizeWords)
            throw new ArgumentException("Overlap must be smaller than the chunk size.", nameof(overlapWords));

        var words = (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var chunks = new List<string>();
        var step = chunkSizeWords - overlapWords;
        for (var start = 0; start < words.Length; start += step)
        {
            chunks.Add(string.Join(' ', words, start, Math.Min(chunkSizeWords, words.Length - start)));
            if (start + chunkSizeWords >= words.Length) break; // last chunk reached the end
        }
        return chunks;
    }
}
