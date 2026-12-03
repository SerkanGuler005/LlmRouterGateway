using LlmRouterGateway.Api.Agent.Interfaces;

namespace LlmRouterGateway.Api.Agent.Services;

public sealed class AgentToolRegistry(IEnumerable<IAgentTool> tools)
{
    private readonly IReadOnlyDictionary<string, IAgentTool> _tools = tools
        .ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

    public IAgentTool? GetTool(string name) =>
        _tools.TryGetValue(name, out var tool) ? tool : null;

    public IReadOnlyCollection<IAgentTool> GetAll() => _tools.Values.ToList();

    public string BuildToolsPromptDescription()
    {
        if (_tools.Count == 0)
            return "Kullanılabilir araç yok.";

        return string.Join(Environment.NewLine, _tools.Values.Select(t =>
            $"- Tool: `{t.Name}` | Açıklama: {t.Description} | Parametreler: {t.ParametersHint}"));
    }
}