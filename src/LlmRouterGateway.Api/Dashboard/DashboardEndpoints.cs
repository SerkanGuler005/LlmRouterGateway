using System.Reflection;
using LlmRouterGateway.Application;

namespace LlmRouterGateway.Api.Dashboard;

public static class DashboardEndpoints
{
    private static readonly Lazy<string> HtmlContent = new(LoadEmbeddedHtml);

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/dashboard", () => Results.Content(HtmlContent.Value, "text/html; charset=utf-8"));

        app.MapGet("/v1/activity", (DashboardActivityStore store) =>
            Results.Ok(store.GetRecent()));

        app.MapPost("/v1/circuits/{modelId}/reset", (string modelId, ICircuitBreakerService circuitBreaker) =>
        {
            circuitBreaker.Reset(modelId);
            return Results.Ok(new { modelId, status = "Closed" });
        });

        return app;
    }

    private static string LoadEmbeddedHtml()
    {
        var assembly = typeof(DashboardEndpoints).Assembly;
        const string resourceName = "LlmRouterGateway.Api.Dashboard.dashboard.html";

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource bulunamadi: {resourceName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}