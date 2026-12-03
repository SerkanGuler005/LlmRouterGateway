using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LlmRouterGateway.Api.Agent.Models;
using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Api.Agent.Services;

public sealed class AgentRunner(
    AgentToolRegistry toolRegistry,
    ILlmRouterService routerService,
    DashboardActivityStore activityStore)
{
    public async Task<AgentRunResponse> RunAsync(
        AgentRunRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sw = Stopwatch.StartNew();
        var maxSteps = Math.Clamp(request.MaxSteps, 1, 8);
        var tenantId = string.IsNullOrWhiteSpace(request.TenantId) ? "default" : request.TenantId;
        var steps = new List<AgentStepRecord>();
        var historyBuilder = new StringBuilder();
        historyBuilder.AppendLine($"Kullanıcı Hedefi: {request.Goal}");

        string finalAnswer = "Hedef tamamlanamadı.";
        string? lastModelId = null;

        for (var step = 1; step <= maxSteps; step++)
        {
            ct.ThrowIfCancellationRequested();

            var prompt = BuildStepPrompt(historyBuilder.ToString());
            var chatRequest = new ChatRequest(
                TenantId: tenantId,
                Prompt: prompt,
                TaskType: "agent",
                PreferredModelId: null,
                Model: request.TierHint,
                MaxFallbackHops: 2);

            var gatewayResponse = await routerService.RouteAndCompleteAsync(chatRequest, ct);
            lastModelId = gatewayResponse.SelectedModelId;

            if (!gatewayResponse.IsSuccess || string.IsNullOrWhiteSpace(gatewayResponse.Content))
            {
                var errMsg = gatewayResponse.ErrorMessage ?? "Model yanıt üretemedi.";
                steps.Add(new AgentStepRecord(step, errMsg, null, null, lastModelId));
                finalAnswer = errMsg;
                break;
            }

            var rawOutput = gatewayResponse.Content.Trim();
            var parsed = TryParseDirective(rawOutput);

            if (parsed is ToolDirective toolCall)
            {
                var tool = toolRegistry.GetTool(toolCall.ToolName);
                string toolOutput;

                if (tool is null)
                {
                    toolOutput = $"Hata: '{toolCall.ToolName}' adında kayıtlı bir araç bulunamadı.";
                }
                else
                {
                    var toolResult = await tool.ExecuteAsync(toolCall.Arguments, ct);
                    toolOutput = toolResult.Succeeded
                        ? toolResult.Output
                        : $"Araç Hatası ({toolResult.ErrorCode ?? "ERROR"}): {toolResult.Output}";
                }

                steps.Add(new AgentStepRecord(
                    StepNumber: step,
                    ThoughtOrRawOutput: rawOutput,
                    ToolName: toolCall.ToolName,
                    ToolOutput: toolOutput,
                    SelectedModelId: lastModelId));

                historyBuilder.AppendLine($"Adım {step} - Araç Çağrısı: {toolCall.ToolName}({toolCall.Arguments.GetRawText()})");
                historyBuilder.AppendLine($"Adım {step} - Araç Çıktısı: {toolOutput}");
                continue;
            }

            finalAnswer = parsed is FinalDirective finalDir
                ? finalDir.Answer
                : rawOutput;

            steps.Add(new AgentStepRecord(
                StepNumber: step,
                ThoughtOrRawOutput: rawOutput,
                ToolName: null,
                ToolOutput: null,
                SelectedModelId: lastModelId));

            break;
        }

        sw.Stop();

        var summaryRequest = new ChatRequest(
            TenantId: tenantId,
            Prompt: $"[Agent] {request.Goal}",
            TaskType: "agent",
            PreferredModelId: null,
            Model: request.TierHint,
            MaxFallbackHops: 0);

        var summaryResponse = new ChatResponse(
            IsSuccess: steps.Count > 0,
            Content: finalAnswer,
            SelectedModelId: lastModelId,
            SelectedTier: null,
            ComplexityScore: 0,
            RoutingReason: $"agent-steps:{steps.Count}",
            Attempts: []);

        activityStore.Add(summaryRequest, summaryResponse, sw.ElapsedMilliseconds);

        return new AgentRunResponse(
            FinalAnswer: finalAnswer,
            Steps: steps,
            TotalSteps: steps.Count,
            ElapsedMs: sw.ElapsedMilliseconds);
    }
    private string BuildStepPrompt(string conversationHistory)
    {
        return $$$"""
        Sen araç kullanabilen yardımcı bir ajansın. Aşağıdaki araçları kullanabilirsin:
        {{{toolRegistry.BuildToolsPromptDescription()}}}

        Yanıt verirken YALNIZCA şu iki JSON formatından birini üret (markdown kod bloğu kullanma):
        1) Araç çağırmak için:
        {"action":"tool","tool":"araç_adı","arguments":{"query":"..."}}

        2) Nihai cevabı vermek için:
        {"action":"final","answer":"kullanıcıya verilecek net cevap"}

        Mevcut Bağlam ve Adımlar:
        {{{conversationHistory}}}
        """;
    }

    private static IDirective TryParseDirective(string raw)
    {
        var cleaned = ExtractJsonCandidate(raw);
        try
        {
            using var doc = JsonDocument.Parse(cleaned);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("action", out var actionProp))
            {
                var action = actionProp.GetString();

                if (string.Equals(action, "tool", StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("tool", out var toolProp) &&
                    !string.IsNullOrWhiteSpace(toolProp.GetString()))
                {
                    var argsElement = root.TryGetProperty("arguments", out var argsProp) &&
                                      argsProp.ValueKind == JsonValueKind.Object
                        ? argsProp.Clone()
                        : JsonDocument.Parse("{}").RootElement.Clone();

                    return new ToolDirective(toolProp.GetString()!, argsElement);
                }

                if (string.Equals(action, "final", StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("answer", out var answerProp) &&
                    !string.IsNullOrWhiteSpace(answerProp.GetString()))
                {
                    return new FinalDirective(answerProp.GetString()!);
                }
            }
        }
        catch (JsonException)
        {
            // Model düz metin döndürdüyse doğrudan final metin olarak kabul et
        }

        return new FinalDirective(raw);
    }

    private static string StripMarkdownCodeFence(string text)
    {
        if (!text.StartsWith("```", StringComparison.Ordinal))
            return text;

        var firstNewLine = text.IndexOf('\n');
        if (firstNewLine < 0)
            return text;

        var withoutHeader = text[(firstNewLine + 1)..];
        var lastFence = withoutHeader.LastIndexOf("```", StringComparison.Ordinal);
        return lastFence >= 0 ? withoutHeader[..lastFence] : withoutHeader;
    }

    private static string ExtractJsonCandidate(string text)
    {
        var cleaned = StripMarkdownCodeFence(text).Trim();
        if (cleaned.StartsWith('{'))
            return cleaned;

        var start = cleaned.IndexOf('{');
        var end = cleaned.LastIndexOf('}');
        if (start >= 0 && end > start)
            return cleaned[start..(end + 1)];

        return cleaned;
    }

    private interface IDirective;
    private sealed record ToolDirective(string ToolName, JsonElement Arguments) : IDirective;
    private sealed record FinalDirective(string Answer) : IDirective;
}