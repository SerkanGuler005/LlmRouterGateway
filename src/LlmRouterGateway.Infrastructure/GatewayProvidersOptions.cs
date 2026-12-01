namespace LlmRouterGateway.Infrastructure;

public sealed class GatewayProvidersOptions
{
    public bool UseSimulatedProvider { get; set; } = true;
    public ProviderTargetOptions FastMini { get; set; } = new()
    {
        BaseUrl = "http://localhost:11434/v1",
        ModelId = "qwen2.5:3b"
    };
    public ProviderTargetOptions BalancedPro { get; set; } = new()
    {
        BaseUrl = "http://localhost:11434/v1",
        ModelId = "qwen2.5:3b"
    };
    public ProviderTargetOptions ReasoningMax { get; set; } = new()
    {
        BaseUrl = "https://api.groq.com/openai/v1",
        ModelId = "openai/gpt-oss-120b"
    };
}

public sealed class ProviderTargetOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ModelId { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}