using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// A watch that lost monitoring continuity is not healthy until reconciliation completes. Failed
/// reconciliation is worse than in-progress: the watch stayed unhealthy after an attempt.
/// </summary>
public sealed class ReconciliationHealthContributor : IHealthContributor
{
    public const string ComponentName = "reconciliation";

    private readonly IWatchReconciliationStateStore _reconciliationStore;

    public ReconciliationHealthContributor(IWatchReconciliationStateStore reconciliationStore)
    {
        _reconciliationStore = reconciliationStore ?? throw new ArgumentNullException(nameof(reconciliationStore));
    }

    public string Name => ComponentName;

    public async Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WatchReconciliationState> unresolved = await _reconciliationStore
            .ListUnresolvedAsync(cancellationToken)
            .ConfigureAwait(false);

        int pending = unresolved.Count(state => state.Status is ReconciliationStatus.Pending or ReconciliationStatus.InProgress);
        int failed = unresolved.Count(state => state.Status == ReconciliationStatus.Failed);

        Dictionary<string, long> metrics = new(3)
        {
            ["unresolved"] = unresolved.Count,
            ["pending"] = pending,
            ["failed"] = failed
        };

        if (unresolved.Count == 0)
        {
            return HealthComponentSnapshot.Healthy(ComponentName, "No watches require reconciliation.", metrics);
        }

        List<HealthFinding> findings = new(unresolved.Count);
        OperationalStatus status = OperationalStatus.Healthy;

        foreach (WatchReconciliationState state in unresolved)
        {
            if (state.Status == ReconciliationStatus.Failed)
            {
                status = HealthStatusRank.Worst(status, OperationalStatus.Failed);
                findings.Add(new HealthFinding(
                    HealthFindingCodes.ReconciliationFailed,
                    OperationalStatus.Failed,
                    state.LastError ?? state.Reason ?? "Watch reconciliation failed.",
                    state.WatchId.ToString()));
                continue;
            }

            status = HealthStatusRank.Worst(status, OperationalStatus.Reconciling);
            findings.Add(new HealthFinding(
                HealthFindingCodes.ReconciliationPending,
                OperationalStatus.Reconciling,
                state.Reason ?? "Watch is reconciling after a continuity gap.",
                state.WatchId.ToString()));
        }

        string summary = failed > 0
            ? $"{failed} watch(es) failed reconciliation; {pending} still reconciling."
            : $"{pending} watch(es) are reconciling after a continuity gap.";

        return new HealthComponentSnapshot(ComponentName, status, summary, findings, metrics);
    }
}
