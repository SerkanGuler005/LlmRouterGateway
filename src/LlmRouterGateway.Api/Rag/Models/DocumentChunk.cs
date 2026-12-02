using System.Text.Json.Serialization;

namespace LlmRouterGateway.Api.Rag.Models;

public sealed record DocumentChunk(
    string Id,
    string DocumentId,
    string Content,
    [property: JsonIgnore] float[] Embedding,
    IReadOnlyDictionary<string, string>? Metadata = null);
public sealed record ScoredChunk(DocumentChunk Chunk, double Score);

public sealed record IngestDocumentRequest(
    string DocumentId,
    string Content,
    int ChunkSize = 500,
    int Overlap = 100,
    Dictionary<string, string>? Metadata = null);

public sealed record IngestDocumentResponse(
    string DocumentId,
    int ChunkCount,
    long ElapsedMs);
