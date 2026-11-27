using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Application;

public interface IComplexityAnalyzer
{
    (int Score, string Reason) Analyze(ChatRequest request);
}

public interface IRoutingPolicy
{
    RoutingDecision Decide(ChatRequest request, IReadOnlyList<ModelProfile> availableModels);
}

public interface ICircuitBreakerService
{
    bool CanExecute(string modelId, DateTimeOffset utcNow, out CircuitSnapshot snapshot);
    void RecordSuccess(string modelId);
    void RecordFailure(string modelId, string errorCode, DateTimeOffset utcNow);
    IReadOnlyList<CircuitSnapshot> GetAllSnapshots(DateTimeOffset utcNow);
}

public interface IModelProviderClient
{
    string ProviderName { get; }
    bool SupportsModel(string modelId);
    Task<ProviderCallResult> GenerateAsync(
        ModelProfile model,
        ChatRequest request,
        CancellationToken cancellationToken);
}

public sealed record ProviderCallResult(
    bool Succeeded,
    string? Content,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public interface ILlmRouterService
{
    Task<ChatResponse> RouteAndCompleteAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default);
}
