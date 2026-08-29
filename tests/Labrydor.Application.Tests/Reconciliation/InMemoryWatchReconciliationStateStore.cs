using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

/// <summary>
/// In-memory <see cref="IWatchReconciliationStateStore"/> that mirrors the SQLite store's state
/// machine, including the rules that a request never resets an in-progress run and that completion
/// returns the watch to pending when a newer request arrived mid-run.
/// </summary>
internal sealed class InMemoryWatchReconciliationStateStore : IWatchReconciliationStateStore
{
    private readonly Dictionary<WatchId, WatchReconciliationState> _states = new();

    public Task RequestAsync(
        WatchId watchId,
        string? reason,
        string? provider,
        DateTimeOffset requestedAtUtc,
        CancellationToken cancellationToken)
    {
        if (_states.TryGetValue(watchId, out WatchReconciliationState? existing)
            && existing.Status == ReconciliationStatus.InProgress)
        {
            _states[watchId] = existing with { Reason = reason, Provider = provider, RequestedAtUtc = requestedAtUtc };
            return Task.CompletedTask;
        }

        int attempts = existing?.Attempts ?? 0;
        _states[watchId] = new WatchReconciliationState(
            watchId,
            ReconciliationStatus.Pending,
            reason,
            provider,
            requestedAtUtc,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            attempts,
            LastError: null);
        return Task.CompletedTask;
    }

    public Task BeginAsync(WatchId watchId, DateTimeOffset startedAtUtc, CancellationToken cancellationToken)
    {
        WatchReconciliationState existing = Require(watchId);
        _states[watchId] = existing with
        {
            Status = ReconciliationStatus.InProgress,
            StartedAtUtc = startedAtUtc,
            CompletedAtUtc = null,
            Attempts = existing.Attempts + 1,
            LastError = null
        };
        return Task.CompletedTask;
    }

    public Task CompleteAsync(WatchId watchId, DateTimeOffset completedAtUtc, CancellationToken cancellationToken)
    {
        WatchReconciliationState existing = Require(watchId);

        if (existing.Status != ReconciliationStatus.InProgress)
        {
            return Task.CompletedTask;
        }

        bool newerRequest = existing.StartedAtUtc is { } started && existing.RequestedAtUtc > started;

        _states[watchId] = existing with
        {
            Status = newerRequest ? ReconciliationStatus.Pending : ReconciliationStatus.Completed,
            CompletedAtUtc = completedAtUtc,
            Reason = newerRequest ? existing.Reason : null,
            LastError = null
        };
        return Task.CompletedTask;
    }

    public Task FailAsync(WatchId watchId, string error, DateTimeOffset failedAtUtc, CancellationToken cancellationToken)
    {
        WatchReconciliationState existing = Require(watchId);
        _states[watchId] = existing with
        {
            Status = ReconciliationStatus.Failed,
            CompletedAtUtc = failedAtUtc,
            LastError = error
        };
        return Task.CompletedTask;
    }

    public Task<WatchReconciliationState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
        => Task.FromResult(_states.TryGetValue(watchId, out WatchReconciliationState? state) ? state : null);

    public Task<IReadOnlyList<WatchReconciliationState>> ListUnresolvedAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WatchReconciliationState> unresolved = _states.Values
            .Where(state => state.IsUnresolved)
            .OrderByDescending(state => state.RequestedAtUtc)
            .ToList();
        return Task.FromResult(unresolved);
    }

    public void Seed(WatchReconciliationState state) => _states[state.WatchId] = state;

    private WatchReconciliationState Require(WatchId watchId)
        => _states.TryGetValue(watchId, out WatchReconciliationState? state)
            ? state
            : throw new InvalidOperationException($"No reconciliation state for watch {watchId}.");
}
