namespace LlmRouterGateway.Infrastructure;

public sealed class ProviderOptions
{
    public bool UseSimulatedProvider { get; set; } = true;
    public string BaseUrl { get; set; } = "http://localhost:11434/v1";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}