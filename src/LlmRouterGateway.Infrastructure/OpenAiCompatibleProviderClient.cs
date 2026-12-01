using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using Microsoft.Extensions.Options;

namespace LlmRouterGateway.Infrastructure;

public sealed class OpenAiCompatibleProviderClient : IModelProviderClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly GatewayProvidersOptions _options;
    private readonly HashSet<string> _supportedModels;

    public OpenAiCompatibleProviderClient(
        IHttpClientFactory httpClientFactory,
        IOptions<GatewayProvidersOptions> options,
        IEnumerable<string>? supportedModels = null)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _supportedModels = (supportedModels ?? ["fast-mini", "balanced-pro", "reasoning-max"])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private const string ProviderName = "OpenAiCompatible";

    public bool SupportsModel(string modelId) => _supportedModels.Contains(modelId);

    public async Task<ProviderCallResult> GenerateAsync(
        ModelProfile model,
        ChatRequest request,
        CancellationToken cancellationToken)
    {
        var target = ResolveTarget(model.Tier);

        if (string.IsNullOrWhiteSpace(target.BaseUrl) || string.IsNullOrWhiteSpace(target.ModelId))
        {
            return new ProviderCallResult(
                Succeeded: false,
                Content: null,
                ErrorCode: "500",
                ErrorMessage: $"Katman saglayici ayari eksik ({model.Tier}).");
        }

        var remoteModel = target.ModelId;
        var baseUri = new Uri(target.BaseUrl.TrimEnd('/') + "/");
        var endpointUri = new Uri(baseUri, "chat/completions");

        var payload = new
        {
            model = remoteModel,
            messages = new[]
            {
                new { role = "user", content = request.Prompt }
            }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpointUri)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json")
        };

        if (!string.IsNullOrWhiteSpace(target.ApiKey))
        {
            httpRequest.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", target.ApiKey);
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, target.TimeoutSeconds)));

        var client = _httpClientFactory.CreateClient(nameof(OpenAiCompatibleProviderClient));

        try
        {
            using var response = await client.SendAsync(httpRequest, cts.Token);
            var rawBody = await response.Content.ReadAsStringAsync(cts.Token);

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = ((int)response.StatusCode).ToString();
                return new ProviderCallResult(
                    Succeeded: false,
                    Content: null,
                    ErrorCode: statusCode,
                    ErrorMessage: $"Saglayici hatasi ({model.Tier} -> {remoteModel}, HTTP {statusCode}): {Truncate(rawBody, 200)}");
            }

            using var doc = JsonDocument.Parse(rawBody);
            var text = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;

            var reply = $"[{model.ModelId} ({remoteModel}) / {model.Tier}] Kiraci={request.TenantId} | Yanit: {text}";
            return new ProviderCallResult(Succeeded: true, Content: reply);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ProviderCallResult(
                Succeeded: false,
                Content: null,
                ErrorCode: "408",
                ErrorMessage: $"Istek zaman asimina ugradi ({model.Tier} -> {remoteModel})");
        }
        catch (HttpRequestException ex)
        {
            return new ProviderCallResult(
                Succeeded: false,
                Content: null,
                ErrorCode: "503",
                ErrorMessage: $"Saglayiciya ulasilamadi ({model.Tier} -> {remoteModel}): {ex.Message}");
        }
    }

    private ProviderTargetOptions ResolveTarget(ModelTier tier) => tier switch
    {
        ModelTier.FastMini => _options.FastMini,
        ModelTier.BalancedPro => _options.BalancedPro,
        ModelTier.ReasoningMax => _options.ReasoningMax,
        _ => _options.FastMini
    };

    private static string Truncate(string value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength
            ? value
            : value[..maxLength] + "...";
}