namespace LlmRouterGateway.Api.Rag.Interfaces;

public interface IEmbeddingClient
{
    Task<float[]> CreateEmbeddingAsync(string text, CancellationToken ct = default);
}
