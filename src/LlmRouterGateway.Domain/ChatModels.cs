namespace LlmRouterGateway.Domain;

public sealed record ChatRequest(
    string TenantId,
    string Prompt,
    string? TaskType = null,
    string? PreferredModelId = null,
    string? Model = null,
    int MaxFallbackHops = 2);

public sealed record RoutingDecision(
    ModelProfile PrimaryModel,
    IReadOnlyList<ModelProfile> FallbackModels,
    int ComplexityScore,
    string Reason);

public sealed record ProviderAttemptRecord(
    string ModelId,
    string ProviderName,
    bool Succeeded,
    bool SkippedByCircuitBreaker,
    long LatencyMs,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record ChatResponse(
    bool IsSuccess,
    string? Content,
    string? SelectedModelId,
    ModelTier? SelectedTier,
    int ComplexityScore,
    string RoutingReason,
    IReadOnlyList<ProviderAttemptRecord> Attempts,
    string? ErrorCode = null,
    string? ErrorMessage = null);
