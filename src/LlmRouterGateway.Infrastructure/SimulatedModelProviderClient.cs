using System.Collections.Concurrent;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Infrastructure;

public sealed class SimulatedModelProviderClient : IModelProviderClient
{
    private readonly ConcurrentDictionary<string, string> _forcedErrors = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _supportedModels;

    public SimulatedModelProviderClient(IEnumerable<string>? supportedModels = null)
    {
        _supportedModels = (supportedModels ?? ["fast-mini", "balanced-pro", "reasoning-max"])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public string ProviderName => "SimulatedGateway";

    public bool SupportsModel(string modelId) => _supportedModels.Contains(modelId);

    public void SetForcedError(string modelId, string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
        {
            _forcedErrors.TryRemove(modelId, out _);
            return;
        }

        _forcedErrors[modelId] = errorCode.Trim().ToUpperInvariant();
    }

    public async Task<ProviderCallResult> GenerateAsync(
        ModelProfile model,
        ChatRequest request,
        CancellationToken cancellationToken)
    {
        var simulatedDelayMs = model.Tier switch
        {
            ModelTier.FastMini => 25,
            ModelTier.BalancedPro => 60,
            ModelTier.ReasoningMax => 120,
            _ => 40
        };

        await Task.Delay(simulatedDelayMs, cancellationToken);

        if (_forcedErrors.TryGetValue(model.ModelId, out var forcedError))
        {
            if (string.Equals(forcedError, "EXCEPTION", StringComparison.OrdinalIgnoreCase))
            {
                throw new TimeoutException($"Simle edilen zaman asimi: {model.ModelId}");
            }

            return new ProviderCallResult(
                Succeeded: false,
                Content: null,
                ErrorCode: forcedError,
                ErrorMessage: $"Simle edilen {forcedError} hatasi ^({model.ModelId}^)");
        }

        var snippet = request.Prompt.Length > 80
            ? request.Prompt[..80] + "..."
            : request.Prompt;

        var reply = $"[{model.ModelId} / {model.Tier}] Kiraci={request.TenantId} | Yanit: {snippet}";
        return new ProviderCallResult(Succeeded: true, Content: reply);
    }
}
