using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using LlmRouterGateway.Api.Rag.Prompts;
using LlmRouterGateway.Api.Rag.Services;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using Xunit;

namespace LlmRouterGateway.Tests.Rag;

public sealed class RagPipelineTests
{
    private sealed class FakeEmbeddingClient : IEmbeddingClient
    {
        public Task<float[]> CreateEmbeddingAsync(string text, CancellationToken ct = default)
        {
            float[] vec = text.Contains("circuit", StringComparison.OrdinalIgnoreCase)
                ? [1.0f, 0.0f, 0.0f]
                : text.Contains("rag", StringComparison.OrdinalIgnoreCase)
                    ? [0.0f, 1.0f, 0.0f]
                    : [0.0f, 0.0f, 1.0f];

            return Task.FromResult(vec);
        }
    }

    private sealed class FakeRouterService(Func<ChatRequest, ChatResponse> handler) : ILlmRouterService
    {
        public int CallCount { get; private set; }
        public ChatRequest? LastRequest { get; private set; }

        public Task<ChatResponse> RouteAndCompleteAsync(
            ChatRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastRequest = request;
            return Task.FromResult(handler(request));
        }
    }

    private static RagService CreateRagService(
        InMemoryVectorStore store,
        ILlmRouterService router)
    {
        return new RagService(
            new RecursiveTextChunker(),
            new FakeEmbeddingClient(),
            store,
            new RagPromptBuilder(),
            router,
            new DashboardActivityStore());
    }

    [Fact]
    public async Task IngestAndAsk_ShouldRetrieveRelevantChunk_AndPassGroundedPromptToRouter()
    {
        var store = new InMemoryVectorStore();
        var router = new FakeRouterService(_ => new ChatResponse(
            IsSuccess: true,
            Content: "Circuit breaker açıkken çağrı atlanır [Kaynak 1].",
            SelectedModelId: "balanced-pro",
            SelectedTier: ModelTier.BalancedPro,
            ComplexityScore: 40,
            RoutingReason: "rag-default",
            Attempts: []));

        var ragService = CreateRagService(store, router);

        await ragService.IngestAsync(new IngestDocumentRequest(
            DocumentId: "doc-1",
            Content: "Circuit breaker açıkken ilgili model çağrısı atlanır ve fallback çalışır.",
            ChunkSize: 200,
            Overlap: 20));

        var response = await ragService.AskAsync(new RagAskRequest(
            Query: "circuit breaker nasıl çalışır?",
            TopK: 2,
            MinScore: 0.70,
            TierHint: "balanced-pro"));

        Assert.Equal(1, router.CallCount);
        Assert.NotNull(router.LastRequest);
        Assert.Contains("[Kaynak 1]", router.LastRequest!.Prompt);
        Assert.Contains("Circuit breaker açıkken", router.LastRequest.Prompt);
        Assert.Equal("balanced-pro", response.RoutedModel);
        Assert.Single(response.Citations);
    }

    [Fact]
    public async Task Ask_WhenNoChunkMatchesThreshold_ShouldReturnEarlyWithoutCallingRouter()
    {
        var store = new InMemoryVectorStore();
        var router = new FakeRouterService(_ => throw new InvalidOperationException("Router çağrılmamalı"));
        var ragService = CreateRagService(store, router);

        await ragService.IngestAsync(new IngestDocumentRequest(
            DocumentId: "doc-rag",
            Content: "RAG akışı vektör araması ile bağlam ekler."));

        var response = await ragService.AskAsync(new RagAskRequest(
            Query: "tamamen alakasız bir konu",
            TopK: 3,
            MinScore: 0.80));

        Assert.Equal(0, router.CallCount);
        Assert.Equal("none", response.RoutedModel);
        Assert.Empty(response.Citations);
    }

    [Fact]
    public async Task Ask_WhenRouterFallsBackToSecondaryModel_ShouldReturnFallbackModelId()
    {
        var store = new InMemoryVectorStore();
        var router = new FakeRouterService(_ => new ChatResponse(
            IsSuccess: true,
            Content: "Yedek modelden gelen RAG yanıtı.",
            SelectedModelId: "fast-mini",
            SelectedTier: ModelTier.FastMini,
            ComplexityScore: 20,
            RoutingReason: "primary-circuit-open-fallback",
            Attempts: []));

        var ragService = CreateRagService(store, router);

        await ragService.IngestAsync(new IngestDocumentRequest(
            DocumentId: "doc-2",
            Content: "Circuit breaker failover senaryosu."));

        var response = await ragService.AskAsync(new RagAskRequest(
            Query: "circuit failover nedir?",
            MinScore: 0.70,
            TierHint: "balanced-pro"));

        Assert.Equal("fast-mini", response.RoutedModel);
        Assert.Contains("Yedek modelden", response.Answer);
    }
}