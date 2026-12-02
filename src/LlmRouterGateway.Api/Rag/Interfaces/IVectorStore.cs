using LlmRouterGateway.Api.Rag.Models;

namespace LlmRouterGateway.Api.Rag.Interfaces;

    public interface IVectorStore
    {
        Task UpsertAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default);
        Task<IReadOnlyList<ScoredChunk>> SearchAsync(float[] queryVector, int topK, double minScore, CancellationToken ct = default);
    }

