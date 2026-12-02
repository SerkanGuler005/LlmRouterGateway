using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using System.Collections.Concurrent;
using System.Numerics.Tensors; // .NET 8 built-in SIMD hızlandırmalı vektör işlemleri

namespace LlmRouterGateway.Api.Rag.Services;

public sealed class InMemoryVectorStore : IVectorStore
{
    private readonly ConcurrentDictionary<string, DocumentChunk> _store = new();

    public Task UpsertAsync(IEnumerable<DocumentChunk> chunks, CancellationToken ct = default)
    {
        foreach (var chunk in chunks)
        {
            _store[chunk.Id] = chunk;
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ScoredChunk>> SearchAsync(
        float[] queryVector, int topK, double minScore, CancellationToken ct = default)
    {
        var results = _store.Values
            .Select(chunk => new ScoredChunk(
                chunk,
                TensorPrimitives.CosineSimilarity(queryVector, chunk.Embedding)))
            .Where(x => x.Score >= minScore)
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .ToList();

        return Task.FromResult<IReadOnlyList<ScoredChunk>>(results);
    }
}