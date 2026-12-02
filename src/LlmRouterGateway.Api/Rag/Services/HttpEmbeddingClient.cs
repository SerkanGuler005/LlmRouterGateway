using LlmRouterGateway.Api.Rag.Interfaces;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace LlmRouterGateway.Api.Rag.Services;

public sealed class HttpEmbeddingClient(HttpClient httpClient, string model = "nomic-embed-text")
    : IEmbeddingClient
{
    public async Task<float[]> CreateEmbeddingAsync(string text, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        // Ollama (/api/embeddings) ve OpenAI-compatible (/v1/embeddings) uyumu için:
        var payload = new { model, prompt = text, input = text };
        using var response = await httpClient.PostAsJsonAsync("/api/embeddings", payload, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<EmbeddingApiResponse>(ct);
        var vector = body?.Embedding ?? body?.Data?.FirstOrDefault()?.Embedding;

        if (vector is null || vector.Length == 0)
            throw new InvalidOperationException("Embedding servisinden geçerli vektör dönmedi.");

        return vector;
    }

    private sealed record EmbeddingApiResponse(
        [property: JsonPropertyName("embedding")] float[]? Embedding,
        [property: JsonPropertyName("data")] List<EmbeddingItem>? Data);

    private sealed record EmbeddingItem(
        [property: JsonPropertyName("embedding")] float[]? Embedding);
}