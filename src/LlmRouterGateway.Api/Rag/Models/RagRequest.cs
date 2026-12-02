namespace LlmRouterGateway.Api.Rag.Models;

public record RagAskRequest(
    string Query,
    int TopK = 3,
    double MinScore = 0.70,
    string? TierHint = "balanced-pro",
    string? TenantId = "default"
);