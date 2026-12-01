using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using System.Collections.Concurrent;

namespace LlmRouterGateway.Api.Dashboard;

public sealed class DashboardActivityStore
{
    private const int MaxEntries = 30;
    private readonly ConcurrentQueue<ActivityEntry> _entries = new();

    public void Add(ChatRequest request, object response, long elapsedMs)
    {
        var prompt = request.Prompt ?? string.Empty;
        var entry = new ActivityEntry(
            Id: Guid.NewGuid().ToString("N")[..8],
            TimestampUtc: DateTimeOffset.UtcNow,
            TenantId: request.TenantId,
            RequestedModel: request.Model,
            PromptPreview: prompt.Length > 80 ? prompt[..80] + "..." : prompt,
            ElapsedMs: elapsedMs,
            Response: response);

        _entries.Enqueue(entry);
        while (_entries.Count > MaxEntries && _entries.TryDequeue(out _)) { }
    }

    public IReadOnlyList<ActivityEntry> GetRecent() =>
        _entries.Reverse().ToArray();

    public sealed record ActivityEntry(
        string Id,
        DateTimeOffset TimestampUtc,
        string? TenantId,
        string? RequestedModel,
        string PromptPreview,
        long ElapsedMs,
        object Response);
}