using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using LlmRouterGateway.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var models = DefaultModelCatalog.CreateDefaultModels();
var provider = new SimulatedModelProviderClient(models.Select(m => m.ModelId));

builder.Services.AddSingleton(models);
builder.Services.AddSingleton<IReadOnlyList<ModelProfile>>(models);
builder.Services.AddSingleton(provider);
builder.Services.AddSingleton<IModelProviderClient>(provider);
builder.Services.AddSingleton<IComplexityAnalyzer, HeuristicComplexityAnalyzer>();
builder.Services.AddSingleton<IRoutingPolicy, TieredRoutingPolicy>();
builder.Services.AddSingleton<ICircuitBreakerService>(_ =>
    new InMemoryCircuitBreakerService(failureThreshold: 2, openDuration: TimeSpan.FromSeconds(20)));
builder.Services.AddSingleton<LlmRouterService>();
builder.Services.AddSingleton(TimeProvider.System); 
var app = builder.Build();

app.MapPost("/v1/chat/completions", async (
    ChatRequest request,
    LlmRouterService router,
    CancellationToken cancellationToken) =>
{
    var result = await router.RouteAndCompleteAsync(request, cancellationToken);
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