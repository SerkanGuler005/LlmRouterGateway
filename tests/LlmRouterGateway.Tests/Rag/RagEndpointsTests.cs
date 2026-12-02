using System.Net;
using System.Net.Http.Json;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace LlmRouterGateway.Tests.Rag;

public sealed class RagEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private sealed class FakeEndpointEmbeddingClient : IEmbeddingClient
    {
        public Task<float[]> CreateEmbeddingAsync(string text, CancellationToken ct = default)
        {
            float[] vec = text.Contains("circuit", StringComparison.OrdinalIgnoreCase)
                ? [1.0f, 0.0f, 0.0f]
                : [0.0f, 1.0f, 0.0f];

            return Task.FromResult(vec);
        }
    }

    [Fact]
    public async Task PostIngest_ThenPostAsk_ShouldReturnOkAndCitations()
    {
        var client = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmbeddingClient>();
                services.AddSingleton<IEmbeddingClient, FakeEndpointEmbeddingClient>();
            });
        }).CreateClient();

        var ingestPayload = new IngestDocumentRequest(
            DocumentId: "api-test-doc",
            Content: "Circuit breaker açıkken hatalı sağlayıcıya istek gönderilmez.",
            ChunkSize: 300,
            Overlap: 20);

        var ingestResponse = await client.PostAsJsonAsync("/v1/rag/ingest", ingestPayload);
        Assert.Equal(HttpStatusCode.OK, ingestResponse.StatusCode);

        var ingestBody = await ingestResponse.Content.ReadFromJsonAsync<IngestDocumentResponse>();
        Assert.NotNull(ingestBody);
        Assert.Equal("api-test-doc", ingestBody!.DocumentId);
        Assert.True(ingestBody.ChunkCount >= 1);

        var askPayload = new RagAskRequest(
            Query: "circuit breaker açıkken ne olur?",
            TopK: 2,
            MinScore: 0.70,
            TierHint: "fast-mini");

        var askResponse = await client.PostAsJsonAsync("/v1/rag/ask", askPayload);
        Assert.Equal(HttpStatusCode.OK, askResponse.StatusCode);

        var askBody = await askResponse.Content.ReadFromJsonAsync<RagAskResponse>();
        Assert.NotNull(askBody);
        Assert.False(string.IsNullOrWhiteSpace(askBody!.Answer));
        Assert.NotEmpty(askBody.Citations);
    }
}