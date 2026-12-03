using System.Text.Json;
using LlmRouterGateway.Api.Agent.Models;

namespace LlmRouterGateway.Api.Agent.Interfaces;

public interface IAgentTool
{
    string Name { get; }
    string Description { get; }
    string ParametersHint { get; }
    Task<AgentToolResult> ExecuteAsync(JsonElement arguments, CancellationToken ct = default);
}