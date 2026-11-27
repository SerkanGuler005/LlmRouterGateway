namespace LlmRouterGateway.Domain;

public enum CircuitStatus
{
    Closed = 0,
    Open = 1,
    HalfOpen = 2
}

public sealed record CircuitSnapshot(
    string ModelId,
    CircuitStatus Status,
    int ConsecutiveFailures,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? RetryAfterUtc,
    string? LastError);
