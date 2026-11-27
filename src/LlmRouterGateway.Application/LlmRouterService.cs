using System.Diagnostics;
using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Application;

public sealed class LlmRouterService(
    IRoutingPolicy routingPolicy,
    ICircuitBreakerService circuitBreaker,
    IEnumerable<IModelProviderClient> providers,
    IReadOnlyList<ModelProfile> models,
    TimeProvider? timeProvider = null) : ILlmRouterService
{
    private readonly IRoutingPolicy _routingPolicy = routingPolicy;
    private readonly ICircuitBreakerService _circuitBreaker = circuitBreaker;
    private readonly IReadOnlyList<IModelProviderClient> _providers = providers.ToList();
    private readonly IReadOnlyList<ModelProfile> _models = models;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<ChatResponse> RouteAndCompleteAsync(
        ChatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var decision = _routingPolicy.Decide(request, _models);
        var candidates = new List<ModelProfile> { decision.PrimaryModel };
        candidates.AddRange(decision.FallbackModels);

        var attempts = new List<ProviderAttemptRecord>();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = _timeProvider.GetUtcNow();

            if (!_circuitBreaker.CanExecute(candidate.ModelId, now, out var snapshot))
            {
                attempts.Add(new ProviderAttemptRecord(
                    candidate.ModelId,
                    candidate.ProviderName,
                    Succeeded: false,
                    SkippedByCircuitBreaker: true,
                    LatencyMs: 0,
                    ErrorCode: "CIRCUIT_OPEN",
                    ErrorMessage: $"Devre aáik ^({snapshot.Status}^)"));
                continue;
            }

            var client = _providers.FirstOrDefault(p => p.SupportsModel(candidate.ModelId));
            if (client is null)
            {
                attempts.Add(new ProviderAttemptRecord(
                    candidate.ModelId,
                    candidate.ProviderName,
                    Succeeded: false,
                    SkippedByCircuitBreaker: false,
                    LatencyMs: 0,
                    ErrorCode: "PROVIDER_NOT_FOUND",
                    ErrorMessage: "Model iáin saglayici bulunamadi"));
                continue;
            }

            var sw = Stopwatch.StartNew();
            try
            {
                var result = await client.GenerateAsync(candidate, request, cancellationToken);
                sw.Stop();

                if (result.Succeeded)
                {
                    _circuitBreaker.RecordSuccess(candidate.ModelId);
                    attempts.Add(new ProviderAttemptRecord(
                        candidate.ModelId,
                        candidate.ProviderName,
                        Succeeded: true,
                        SkippedByCircuitBreaker: false,
                        LatencyMs: sw.ElapsedMilliseconds,
                        ErrorCode: null,
                        ErrorMessage: null));

                    return new ChatResponse(
                        IsSuccess: true,
                        Content: result.Content,
                        SelectedModelId: candidate.ModelId,
                        SelectedTier: candidate.Tier,
                        ComplexityScore: decision.ComplexityScore,
                        RoutingReason: decision.Reason,
                        Attempts: attempts);
                }

                var errCode = result.ErrorCode ?? "PROVIDER_ERROR";
                _circuitBreaker.RecordFailure(candidate.ModelId, errCode, _timeProvider.GetUtcNow());
                attempts.Add(new ProviderAttemptRecord(
                    candidate.ModelId,
                    candidate.ProviderName,
                    Succeeded: false,
                    SkippedByCircuitBreaker: false,
                    LatencyMs: sw.ElapsedMilliseconds,
                    ErrorCode: errCode,
                    ErrorMessage: result.ErrorMessage));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                sw.Stop();
                _circuitBreaker.RecordFailure(candidate.ModelId, "TIMEOUT_OR_EXCEPTION", _timeProvider.GetUtcNow());
                attempts.Add(new ProviderAttemptRecord(
                    candidate.ModelId,
                    candidate.ProviderName,
                    Succeeded: false,
                    SkippedByCircuitBreaker: false,
                    LatencyMs: sw.ElapsedMilliseconds,
                    ErrorCode: "TIMEOUT_OR_EXCEPTION",
                    ErrorMessage: ex.Message));
            }
        }

        var lastError = attempts.LastOrDefault();
        return new ChatResponse(
            IsSuccess: false,
            Content: null,
            SelectedModelId: null,
            SelectedTier: null,
            ComplexityScore: decision.ComplexityScore,
            RoutingReason: decision.Reason,
            Attempts: attempts,
            ErrorCode: lastError?.ErrorCode ?? "ALL_MODELS_FAILED",
            ErrorMessage: "Birincil ve yedek modeller yanit Åretemedi.");
    }
}
