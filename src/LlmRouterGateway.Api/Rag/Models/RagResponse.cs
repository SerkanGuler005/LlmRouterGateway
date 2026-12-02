namespace LlmRouterGateway.Api.Rag.Models;
public record RagAskResponse(
    string Answer,
    IReadOnlyList<ScoredChunk> Citations,
    string RoutedModel,
    long ElapsedMs
);