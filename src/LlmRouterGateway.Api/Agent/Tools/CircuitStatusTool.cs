using System.Text.Json;
using LlmRouterGateway.Api.Agent.Interfaces;
using LlmRouterGateway.Api.Agent.Models;
using LlmRouterGateway.Api.Dashboard;

namespace LlmRouterGateway.Api.Agent.Tools;

public sealed class CircuitStatusTool(DashboardActivityStore activityStore) : IAgentTool
{
    public string Name => "circuit_status";

    public string Description =>
        "Son istek aktivitelerinden model/katman deneme ve yönlendirme durum özetini getirir.";

    public string ParametersHint => """{}""";

    public Task<AgentToolResult> ExecuteAsync(JsonElement arguments, CancellationToken ct = default)
    {
        var entries = activityStore.GetRecent().Take(10);
        var summary = entries.Select(e => new
        {
            e.Id,
            e.TimestampUtc,
            e.TenantId,
            e.RequestedModel,
            e.ElapsedMs,
            e.PromptPreview
        });

        return Task.FromResult(new AgentToolResult(true, JsonSerializer.Serialize(summary)));
    }
}