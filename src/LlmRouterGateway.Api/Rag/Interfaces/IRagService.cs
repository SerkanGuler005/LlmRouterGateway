using LlmRouterGateway.Api.Rag.Models;

namespace LlmRouterGateway.Api.Rag.Interfaces;

public interface IRagService
{
    Task<IngestDocumentResponse> IngestAsync(IngestDocumentRequest request, CancellationToken ct = default);
    Task<RagAskResponse> AskAsync(RagAskRequest request, CancellationToken ct = default);
}