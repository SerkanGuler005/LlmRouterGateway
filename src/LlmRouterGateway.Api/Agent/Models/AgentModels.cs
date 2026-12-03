using System.Text.Json;

namespace LlmRouterGateway.Api.Agent.Models;

public sealed record AgentRunRequest(
    string Goal,
    string? TenantId = null,
    string? TierHint = null,
    int MaxSteps = 4);

public sealed record AgentToolCall(
    string ToolName,
    JsonElement Arguments);

public sealed record AgentStepRecord(
    int StepNumber,
    string ThoughtOrRawOutput,
    string? ToolName,
    string? ToolOutput,
    string? SelectedModelId);

public sealed record AgentRunResponse(
    string FinalAnswer,
    IReadOnlyList<AgentStepRecord> Steps,
    int TotalSteps,
    long ElapsedMs);

public sealed record AgentToolResult(
    bool Succeeded,
    string Output,
    string? ErrorCode = null);