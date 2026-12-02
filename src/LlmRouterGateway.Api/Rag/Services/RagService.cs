using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using LlmRouterGateway.Api.Rag.Prompts;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using System.Diagnostics;

namespace LlmRouterGateway.Api.Rag.Services;

public sealed class RagService(
    ITextChunker textChunker,
    IEmbeddingClient embeddingClient,
    IVectorStore vectorStore,
    RagPromptBuilder promptBuilder,
    ILlmRouterService routerService,
    DashboardActivityStore activityStore) : IRagService
{
    public async Task<IngestDocumentResponse> IngestAsync(
        IngestDocumentRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();

        var pieces = textChunker.ChunkText(request.Content, request.ChunkSize, request.Overlap);
        var chunks = new List<DocumentChunk>(pieces.Count);

        for (var i = 0; i < pieces.Count; i++)
        {
            var embedding = await embeddingClient.CreateEmbeddingAsync(pieces[i], ct);
            chunks.Add(new DocumentChunk(
                Id: $"{request.DocumentId}-chunk-{i}",
                DocumentId: request.DocumentId,
                Content: pieces[i],
                Embedding: embedding,
                Metadata: request.Metadata));
        }

        await vectorStore.UpsertAsync(chunks, ct);
        sw.Stop();

        return new IngestDocumentResponse(request.DocumentId, chunks.Count, sw.ElapsedMilliseconds);
    }

    public async Task<RagAskResponse> AskAsync(RagAskRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();

        var queryEmbedding = await embeddingClient.CreateEmbeddingAsync(request.Query, ct);
        var relevantChunks = await vectorStore.SearchAsync(
            queryEmbedding, request.TopK, request.MinScore, ct);

        if (relevantChunks.Count == 0)
        {
            sw.Stop();
            return new RagAskResponse(
                "Sağlanan kaynaklarda bu soruyla ilgili yeterli bilgi bulunamadı.",
                [],
                "none",
                sw.ElapsedMilliseconds);
        }

        var combinedPrompt = promptBuilder.BuildPrompt(request.Query, relevantChunks);

        var chatRequest = new ChatRequest(
            TenantId: string.IsNullOrWhiteSpace(request.TenantId) ? "default" : request.TenantId,
            Prompt: combinedPrompt,
            TaskType: "rag",
            PreferredModelId: null,
            Model: request.TierHint,
            MaxFallbackHops: 2);

        var gatewayResponse = await routerService.RouteAndCompleteAsync(chatRequest, ct);
        sw.Stop();

        activityStore.Add(chatRequest, gatewayResponse, sw.ElapsedMilliseconds);

        if (!gatewayResponse.IsSuccess || string.IsNullOrWhiteSpace(gatewayResponse.Content))
        {
            return new RagAskResponse(
                gatewayResponse.ErrorMessage ?? "Model yanıt üretemedi.",
                relevantChunks,
                gatewayResponse.SelectedModelId ?? "none",
                sw.ElapsedMilliseconds);
        }

        return new RagAskResponse(
           NormalizeAnswerText(gatewayResponse.Content),
            relevantChunks,
            gatewayResponse.SelectedModelId ?? request.TierHint ?? "unknown",
            sw.ElapsedMilliseconds);
    }
    private static string NormalizeAnswerText(string text)
    {
        return text
            .Replace('\u202F', ' ') // Narrow No-Break Space
            .Replace('\u00A0', ' ') // Non-Breaking Space
            .Trim();
    }
}