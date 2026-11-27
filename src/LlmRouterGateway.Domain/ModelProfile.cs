namespace LlmRouterGateway.Domain;

public sealed record ModelProfile(
    string ModelId,
    string ProviderName,
    ModelTier Tier,
    decimal InputCostPer1kTokens,
    decimal OutputCostPer1kTokens,
    int MaxContextTokens,
    bool IsEnabled = true);
