using System.Net;
using System.Text;
using System.Text.Json;
using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using LlmRouterGateway.Api.Rag.Prompts;
using LlmRouterGateway.Api.Rag.Services;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using Xunit;

namespace LlmRouterGateway.Tests.Rag;

public sealed class RagHttpEndToEndTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(responder(request));
        }
    }

    private sealed class StubRouterService(Func<ChatRequest, ChatResponse> responder) : ILlmRouterService
    {
        public ChatRequest? LastRequest { get; private set; }

        public Task<ChatResponse> RouteAndCompleteAsync(
            ChatRequest request,
            CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(responder(request));
        }
    }

    [Fact]
    public async Task EndToEnd_ChunkIngestAndAsk_ShouldCallEmbeddingHttpEndpoint_AndReturnGroundedAnswer()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            // Ollama (/api/embeddings) veya OpenAI (/v1/embeddings) uyumlu JSON dönelim
            float[] vector = req.RequestUri?.AbsolutePath.Contains("embeddings", StringComparison.OrdinalIgnoreCase) == true
                ? [0.95f, 0.05f, 0.0f]
                : [0.0f, 0.0f, 1.0f];

            var json = JsonSerializer.Serialize(new { embedding = vector });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost:11434")
        };

        IEmbeddingClient embeddingClient = new HttpEmbeddingClient(httpClient, "nomic-embed-text");
        ITextChunker chunker = new RecursiveTextChunker();
        IVectorStore vectorStore = new InMemoryVectorStore();
        var promptBuilder = new RagPromptBuilder();
        var activityStore = new DashboardActivityStore();

        var router = new StubRouterService(_ => new ChatResponse(
            IsSuccess: true,
            Content: "Fallback, birincil model başarısız olduğunda yedek modele geçer [Kaynak 1].",
            SelectedModelId: "balanced-pro",
            SelectedTier: ModelTier.BalancedPro,
            ComplexityScore: 35,
            RoutingReason: "rag-e2e",
            Attempts: []));

        var ragService = new RagService(chunker, embeddingClient, vectorStore, promptBuilder, router, activityStore);

        var longDoc = string.Join(" ", Enumerable.Repeat(
            "Fallback mekanizması birincil sağlayıcı hata verdiğinde veya devre açıldığında yedek modeli devreye alır.",
            12));

        var ingestResult = await ragService.IngestAsync(new IngestDocumentRequest(
            DocumentId: "resilience-guide",
            Content: longDoc,
            ChunkSize: 220,
            Overlap: 30));

        Assert.True(ingestResult.ChunkCount >= 2);
        Assert.Equal(ingestResult.ChunkCount, handler.RequestCount);

        var askResult = await ragService.AskAsync(new RagAskRequest(
            Query: "Fallback nasıl çalışır?",
            TopK: 2,
            MinScore: 0.70,
            TierHint: "balanced-pro"));

        Assert.Equal(ingestResult.ChunkCount + 1, handler.RequestCount); // +1 query embedding
        Assert.NotNull(router.LastRequest);
        Assert.Contains("[Kaynak 1]", router.LastRequest!.Prompt);
        Assert.Contains("Fallback", askResult.Answer);
        Assert.NotEmpty(askResult.Citations);
    }
}