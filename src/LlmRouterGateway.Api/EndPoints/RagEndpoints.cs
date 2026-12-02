using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;

namespace LlmRouterGateway.Api.EndPoints;

public static class RagEndpoints
{
    public static IEndpointRouteBuilder MapRagEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/v1/rag").WithTags("RAG");

        group.MapPost("/ingest", async (
            IngestDocumentRequest request,
            IRagService ragService,
            CancellationToken ct) =>
        {
            var result = await ragService.IngestAsync(request, ct);
            return Results.Ok(result);
        });

        group.MapPost("/ask", async (
            RagAskRequest request,
            IRagService ragService,
            CancellationToken ct) =>
        {
            var result = await ragService.AskAsync(request, ct);
            return Results.Ok(result);
        });

        return app;
    }
}