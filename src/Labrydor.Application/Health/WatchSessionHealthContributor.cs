using Labrydor.Application.Monitoring;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Surfaces monitor-lifecycle faults (missing roots, missing providers, failed starts) without
/// treating operator-paused watches as failures.
/// </summary>
public sealed class WatchSessionHealthContributor : IHealthContributor
{
    public const string ComponentName = "watchSessions";

    private readonly IWatchSessionManager _sessions;

    public WatchSessionHealthContributor(IWatchSessionManager sessions)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
    }

    public string Name => ComponentName;

    public Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WatchSessionSnapshot> snapshots = _sessions.GetSnapshots();
        int running = snapshots.Count(snapshot => !snapshot.Paused && snapshot.SessionState == MonitorSessionState.Running);
        int paused = snapshots.Count(snapshot => snapshot.Paused);
        int faulted = snapshots.Count(snapshot => snapshot.FaultCode is not null);

        Dictionary<string, long> metrics = new(4)
        {
            ["tracked"] = snapshots.Count,
            ["running"] = running,
            ["paused"] = paused,
            ["faulted"] = faulted
        };

        if (snapshots.Count == 0)
        {
            return Task.FromResult(HealthComponentSnapshot.Healthy(ComponentName, "No watch monitor sessions are tracked.", metrics));
        }

        List<HealthFinding> findings = new();
        OperationalStatus status = OperationalStatus.Healthy;

        foreach (WatchSessionSnapshot snapshot in snapshots.Where(candidate => candidate.FaultCode is not null))
        {
            OperationalStatus findingStatus = snapshot.FaultCode == HealthFindingCodes.WatchRootUnavailable
                ? OperationalStatus.Degraded
                : OperationalStatus.Failed;
            status = HealthStatusRank.Worst(status, findingStatus);
            findings.Add(new HealthFinding(
                snapshot.FaultCode!,
                findingStatus,
                snapshot.FaultReason ?? "Watch monitor session is unhealthy.",
                snapshot.WatchId.ToString()));
        }

        string summary = faulted == 0
            ? $"{running} watch session(s) running, {paused} paused."
            : $"{faulted} watch session(s) have monitor faults; {running} running.";

        return Task.FromResult(new HealthComponentSnapshot(ComponentName, status, summary, findings, metrics));
    }
}
