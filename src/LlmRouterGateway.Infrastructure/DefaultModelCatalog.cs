using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Infrastructure;

public static class DefaultModelCatalog
{
    public static IReadOnlyList<ModelProfile> CreateDefaultModels(string providerName = "OpenAiCompatible") =>
    [
        new ModelProfile(
            ModelId: "fast-mini",
            ProviderName: providerName,
            Tier: ModelTier.FastMini,
            InputCostPer1kTokens: 0.00015m,
            OutputCostPer1kTokens: 0.00060m,
            MaxContextTokens: 32000),
        new ModelProfile(
            ModelId: "balanced-pro",
            ProviderName: providerName,
            Tier: ModelTier.BalancedPro,
            InputCostPer1kTokens: 0.00250m,
            OutputCostPer1kTokens: 0.01000m,
            MaxContextTokens: 128000),
        new ModelProfile(
            ModelId: "reasoning-max",
            ProviderName: providerName,
            Tier: ModelTier.ReasoningMax,
            InputCostPer1kTokens: 0.01500m,
            OutputCostPer1kTokens: 0.06000m,
            MaxContextTokens: 200000)
    ];
}