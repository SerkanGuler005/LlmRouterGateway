using LlmRouterGateway.Api.Rag.Interfaces;

namespace LlmRouterGateway.Api.Rag.Services;

public sealed class RecursiveTextChunker : ITextChunker
{
    private static readonly string[] Separators = ["\r\n\r\n", "\n\n", "\r\n", "\n", ". ", " ", ""];

    public IReadOnlyList<string> ChunkText(string text, int chunkSize = 500, int overlap = 100)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        if (chunkSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(chunkSize));

        if (overlap < 0 || overlap >= chunkSize)
            throw new ArgumentOutOfRangeException(nameof(overlap));

        var normalized = text.Replace("\r\n", "\n").Trim();
        if (normalized.Length <= chunkSize)
            return [normalized];

        var pieces = SplitRecursive(normalized, chunkSize, separatorIndex: 0);
        var chunks = new List<string>();
        var current = string.Empty;

        foreach (var piece in pieces)
        {
            if (current.Length == 0)
            {
                current = piece;
                continue;
            }

            var candidate = $"{current}\n{piece}";
            if (candidate.Length <= chunkSize)
            {
                current = candidate;
            }
            else
            {
                chunks.Add(current.Trim());
                var tail = current.Length > overlap ? current[^overlap..] : current;
                current = $"{tail}\n{piece}".Trim();
            }
        }

        if (!string.IsNullOrWhiteSpace(current))
            chunks.Add(current.Trim());

        return chunks;
    }

    private static List<string> SplitRecursive(string input, int maxLength, int separatorIndex)
    {
        if (input.Length <= maxLength || separatorIndex >= Separators.Length)
            return [input];

        var sep = Separators[separatorIndex];
        if (string.IsNullOrEmpty(sep))
        {
            var hardChunks = new List<string>();
            for (var i = 0; i < input.Length; i += maxLength)
            {
                hardChunks.Add(input[i..Math.Min(i + maxLength, input.Length)]);
            }
            return hardChunks;
        }

        var parts = input.Split(sep, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 1)
            return SplitRecursive(input, maxLength, separatorIndex + 1);

        var result = new List<string>();
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (string.IsNullOrEmpty(trimmed))
                continue;

            if (trimmed.Length > maxLength)
                result.AddRange(SplitRecursive(trimmed, maxLength, separatorIndex + 1));
            else
                result.Add(trimmed);
        }

        return result;
    }
}