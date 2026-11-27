using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Application;

public sealed class TieredRoutingPolicy(IComplexityAnalyzer complexityAnalyzer) : IRoutingPolicy
{
    private readonly IComplexityAnalyzer _complexityAnalyzer = complexityAnalyzer;

    public RoutingDecision Decide(ChatRequest request, IReadOnlyList<ModelProfile> availableModels)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(availableModels);

        var enabled = availableModels.Where(m => m.IsEnabled).ToList();
        if (enabled.Count == 0)
        {
            throw new InvalidOperationException("Aktif model profili bulunamadi.");
        }

        var (score, reason) = _complexityAnalyzer.Analyze(request);

        ModelProfile? primary = null;
        var decisionReason = reason;

        if (!string.IsNullOrWhiteSpace(request.PreferredModelId))
        {
            primary = enabled.FirstOrDefault(m =>
                string.Equals(m.ModelId, request.PreferredModelId, StringComparison.OrdinalIgnoreCase));
            if (primary is not null)
            {
                decisionReason = $"tercih edilen model ^({primary.ModelId}^) + {reason}";
            }
        }

        if (primary is null)
        {
            var targetTier = score >= 65
                ? ModelTier.ReasoningMax
                : score >= 35
                    ? ModelTier.BalancedPro
                    : ModelTier.FastMini;

            primary = enabled.FirstOrDefault(m => m.Tier == targetTier)
                      ?? enabled.OrderByDescending(m => m.Tier).First();
            decisionReason = $"hedef katman {targetTier} ^({reason}^)";
        }

        var maxHops = Math.Max(0, request.MaxFallbackHops);
        var fallbacks = enabled
            .Where(m => !string.Equals(m.ModelId, primary.ModelId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => m.Tier)
            .ThenBy(m => m.InputCostPer1kTokens)
            .Take(maxHops)
            .ToList();

        return new RoutingDecision(primary, fallbacks, score, decisionReason);
    }
}
