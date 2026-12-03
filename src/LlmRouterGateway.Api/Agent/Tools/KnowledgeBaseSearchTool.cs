using System.Text.Json;
using LlmRouterGateway.Api.Agent.Interfaces;
using LlmRouterGateway.Api.Agent.Models;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;

namespace LlmRouterGateway.Api.Agent.Tools;

public sealed class KnowledgeBaseSearchTool(IRagService ragService) : IAgentTool
{
    public string Name => "knowledge_base_search";

    public string Description =>
        "Yüklenen doküman ve politika kaynaklarında semantik arama yaparak soruya dayanaklı bilgi getirir.";

    public string ParametersHint =>
        """{"query": "string (zorunlu)", "topK": 3, "minScore": 0.5}""";

    public async Task<AgentToolResult> ExecuteAsync(JsonElement arguments, CancellationToken ct = default)
    {
        if (!arguments.TryGetProperty("query", out var queryProp) ||
            string.IsNullOrWhiteSpace(queryProp.GetString()))
        {
            return new AgentToolResult(false, "Geçerli bir 'query' parametresi verilmedi.", "INVALID_ARGS");
        }

        var query = queryProp.GetString()!;
        var topK = arguments.TryGetProperty("topK", out var topKProp) && topKProp.TryGetInt32(out var k)
            ? Math.Clamp(k, 1, 10)
            : 3;
        var minScore = arguments.TryGetProperty("minScore", out var scoreProp) && scoreProp.TryGetDouble(out var s)
            ? s
            : 0.50;

        var ragResponse = await ragService.AskAsync(
            new RagAskRequest(Query: query, TopK: topK, MinScore: minScore),
            ct);

        return new AgentToolResult(true, ragResponse.Answer);
    }
}