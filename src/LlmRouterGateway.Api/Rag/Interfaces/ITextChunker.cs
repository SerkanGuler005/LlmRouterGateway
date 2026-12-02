namespace LlmRouterGateway.Api.Rag.Interfaces;

public interface ITextChunker
{
    IReadOnlyList<string> ChunkText(string text, int chunkSize = 500, int overlap = 100);
}