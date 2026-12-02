using System.Collections.Concurrent;
using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Application;

public sealed class InMemoryCircuitBreakerService(
    int failureThreshold = 2,
    TimeSpan? openDuration = null) : ICircuitBreakerService
{
    private readonly int _failureThreshold = Math.Max(1, failureThreshold);
    private readonly TimeSpan _openDuration = openDuration ?? TimeSpan.FromSeconds(15);
    private readonly ConcurrentDictionary<string, CircuitEntry> _circuits = new(StringComparer.OrdinalIgnoreCase);

    public bool CanExecute(string modelId, DateTimeOffset utcNow, out CircuitSnapshot snapshot)
    {
        var entry = _circuits.GetOrAdd(modelId, id => new CircuitEntry(id));
        lock (entry.SyncRoot)
        {
            if (entry.Status == CircuitStatus.Open)
            {
                if (entry.OpenedAtUtc.HasValue && utcNow - entry.OpenedAtUtc.Value >= _openDuration)
                {
                    entry.Status = CircuitStatus.HalfOpen;
                    entry.HalfOpenTrialInFlight = true;
                    snapshot = ToSnapshot(entry, utcNow);
                    return true;
                }

                snapshot = ToSnapshot(entry, utcNow);
                return false;
            }

            if (entry.Status == CircuitStatus.HalfOpen)
            {
                if (entry.HalfOpenTrialInFlight)
                {
                    snapshot = ToSnapshot(entry, utcNow);
                    return false;
                }

                entry.HalfOpenTrialInFlight = true;
                snapshot = ToSnapshot(entry, utcNow);
                return true;
            }

            snapshot = ToSnapshot(entry, utcNow);
            return true;
        }
    }

    public void RecordSuccess(string modelId)
    {
        if (!_circuits.TryGetValue(modelId, out var entry))
        {
            return;
        }

        lock (entry.SyncRoot)
        {
            entry.Status = CircuitStatus.Closed;
            entry.ConsecutiveFailures = 0;
            entry.OpenedAtUtc = null;
            entry.HalfOpenTrialInFlight = false;
            entry.LastError = null;
        }
    }

    public void RecordFailure(string modelId, string errorCode, DateTimeOffset utcNow)
    {
        var entry = _circuits.GetOrAdd(modelId, id => new CircuitEntry(id));
        lock (entry.SyncRoot)
        {
            entry.ConsecutiveFailures++;
            entry.LastError = errorCode;
            entry.HalfOpenTrialInFlight = false;

            if (entry.Status == CircuitStatus.HalfOpen || entry.ConsecutiveFailures >= _failureThreshold)
            {
                entry.Status = CircuitStatus.Open;
                entry.OpenedAtUtc = utcNow;
            }
        }
    }

    public IReadOnlyList<CircuitSnapshot> GetAllSnapshots(DateTimeOffset utcNow)
    {
        return _circuits.Values
            .Select(e =>
            {
                lock (e.SyncRoot)
                {
                    return ToSnapshot(e, utcNow);
                }
            })
            .OrderBy(s => s.ModelId)
            .ToList();
    }

    private CircuitSnapshot ToSnapshot(CircuitEntry entry, DateTimeOffset utcNow)
    {
        DateTimeOffset? retryAfter = entry.Status == CircuitStatus.Open && entry.OpenedAtUtc.HasValue
            ? entry.OpenedAtUtc.Value + _openDuration
            : null;

        return new CircuitSnapshot(
            entry.ModelId,
            entry.Status,
            entry.ConsecutiveFailures,
            entry.OpenedAtUtc,
            retryAfter,
            entry.LastError);
    }

    public void Reset(string modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return;
        }

        if (!_circuits.TryGetValue(modelId, out var entry))
        {
            return;
        }

        lock (entry.SyncRoot)
        {
            entry.Status = CircuitStatus.Closed;
            entry.ConsecutiveFailures = 0;
            entry.OpenedAtUtc = null;
            entry.HalfOpenTrialInFlight = false;
            entry.LastError = null;
        }
    }
    private sealed class CircuitEntry(string modelId)
    {
        public object SyncRoot { get; } = new();
        public string ModelId { get; } = modelId;
        public CircuitStatus Status { get; set; } = CircuitStatus.Closed;
        public int ConsecutiveFailures { get; set; }
        public DateTimeOffset? OpenedAtUtc { get; set; }
        public bool HalfOpenTrialInFlight { get; set; }
        public string? LastError { get; set; }
    }
}
