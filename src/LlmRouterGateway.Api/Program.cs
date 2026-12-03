using LlmRouterGateway.Api.Agent.Interfaces;
using LlmRouterGateway.Api.Agent.Models;
using LlmRouterGateway.Api.Agent.Services;
using LlmRouterGateway.Api.Agent.Tools;
using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Api.EndPoints;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Prompts;
using LlmRouterGateway.Api.Rag.Services;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using LlmRouterGateway.Infrastructure;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Text.Encodings.Web;
var builder = WebApplication.CreateBuilder(args);

var useSimulated = builder.Configuration.GetValue<bool>("GatewayProviders:UseSimulatedProvider");
var models = DefaultModelCatalog.CreateDefaultModels(
    useSimulated ? "SimulatedGateway" : "OpenAiCompatible");
var modelIds = models.Select(m => m.ModelId).ToArray();

builder.Services.AddSingleton(models);
builder.Services.AddSingleton<IReadOnlyList<ModelProfile>>(models);
builder.Services.AddSingleton<DashboardActivityStore>();

builder.Services.Configure<ProviderOptions>(builder.Configuration.GetSection("Provider"));
builder.Services.Configure<GatewayProvidersOptions>(builder.Configuration.GetSection("GatewayProviders"));
builder.Services.AddHttpClient(nameof(OpenAiCompatibleProviderClient));

builder.Services.AddSingleton(_ => new SimulatedModelProviderClient(modelIds));
builder.Services.AddSingleton(sp =>
    new OpenAiCompatibleProviderClient(
        sp.GetRequiredService<IHttpClientFactory>(),
        sp.GetRequiredService<IOptions<GatewayProvidersOptions>>(),
        modelIds));

builder.Services.AddSingleton<IModelProviderClient>(sp =>
{
    var options = sp.GetRequiredService<IOptions<GatewayProvidersOptions>>().Value;
    return options.UseSimulatedProvider
        ? sp.GetRequiredService<SimulatedModelProviderClient>()
        : sp.GetRequiredService<OpenAiCompatibleProviderClient>();
});
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});
builder.Services.AddScoped<IAgentTool, KnowledgeBaseSearchTool>();
builder.Services.AddScoped<IAgentTool, CircuitStatusTool>();
builder.Services.AddScoped<AgentToolRegistry>();
builder.Services.AddScoped<AgentRunner>();
builder.Services.AddSingleton<IComplexityAnalyzer, HeuristicComplexityAnalyzer>();
builder.Services.AddSingleton<IRoutingPolicy, TieredRoutingPolicy>();
builder.Services.AddSingleton<ICircuitBreakerService>(_ =>
    new InMemoryCircuitBreakerService(failureThreshold: 2, openDuration: TimeSpan.FromSeconds(20)));
builder.Services.AddSingleton<LlmRouterService>();
builder.Services.AddSingleton<ILlmRouterService>(sp => sp.GetRequiredService<LlmRouterService>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ITextChunker, RecursiveTextChunker>();
builder.Services.AddSingleton<IVectorStore, InMemoryVectorStore>();
builder.Services.AddSingleton<RagPromptBuilder>();
builder.Services.AddHttpClient<IEmbeddingClient, HttpEmbeddingClient>(client =>
{
    var baseUrl = builder.Configuration["Rag:EmbeddingBaseUrl"] ?? "http://localhost:11434";
    client.BaseAddress = new Uri(baseUrl);
});
builder.Services.AddScoped<IRagService, RagService>();
var app = builder.Build();
app.MapRagEndpoints();
app.MapDashboardEndpoints();
app.MapPost("/v1/agent/run", async (
    AgentRunRequest request,
    AgentRunner runner,
    CancellationToken ct) =>
{
    var result = await runner.RunAsync(request, ct);
    return Results.Ok(result);
});
app.MapPost("/v1/chat/completions", async (
    ChatRequest request,
    LlmRouterService router,
    DashboardActivityStore activity,
    CancellationToken cancellationToken) =>
{
    var sw = Stopwatch.StartNew();
    var result = await router.RouteAndCompleteAsync(request, cancellationToken);
    sw.Stop();

    activity.Add(request, result, sw.ElapsedMilliseconds);

    return result.IsSuccess
        ? Results.Ok(result)
        : Results.Json(result, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapGet("/v1/circuits", (ICircuitBreakerService breaker, TimeProvider? timeProvider) =>
{
    var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
    return Results.Ok(breaker.GetAllSnapshots(now));
});

app.MapPost("/v1/admin/simulate-error", (SimulateErrorRequest req, SimulatedModelProviderClient client) =>
{
    client.SetForcedError(req.ModelId, req.ErrorCode);
    return Results.Ok(new { req.ModelId, req.ErrorCode });
});

app.Run();

public sealed record SimulateErrorRequest(string ModelId, string? ErrorCode);
public partial class Program { }