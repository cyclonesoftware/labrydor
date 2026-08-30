using Labrydor.Application.Health;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Snmp;

/// <summary>
/// Decides which operational traps to emit when health changes. Startup of a healthy Agent is silent;
/// a Warning-or-worse first snapshot, a status change, rising queue pressure, and new failed
/// reconciliations each produce a trap.
/// </summary>
public static class HealthTrapDiffer
{
    public static IReadOnlyList<SnmpTrapRequest> Diff(string nodeName, HealthSnapshot? previous, HealthSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);

        List<SnmpTrapRequest> traps = new();

        if (previous is null)
        {
            if (HealthStatusRank.Rank(current.Status) >= HealthStatusRank.Rank(OperationalStatus.Warning))
            {
                traps.Add(LabrydorTrapFactory.HealthChanged(nodeName, previousStatus: null, current));
            }

            if (current.QueuePressure != QueuePressureLevel.None)
            {
                traps.Add(LabrydorTrapFactory.QueuePressure(nodeName, current));
            }

            AddNewWatchFailures(traps, nodeName, previous: Array.Empty<HealthFinding>(), current);
            return traps;
        }

        if (previous.Status != current.Status)
        {
            traps.Add(LabrydorTrapFactory.HealthChanged(nodeName, previous.Status, current));
        }

        if (current.QueuePressure > previous.QueuePressure)
        {
            traps.Add(LabrydorTrapFactory.QueuePressure(nodeName, current));
        }

        AddNewWatchFailures(traps, nodeName, PreviousWatchFindings(previous), current);
        return traps;
    }

    private static void AddNewWatchFailures(
        List<SnmpTrapRequest> traps,
        string nodeName,
        IReadOnlyList<HealthFinding> previous,
        HealthSnapshot current)
    {
        HashSet<string> previousKeys = previous
            .Select(FindingKey)
            .ToHashSet(StringComparer.Ordinal);

        foreach (HealthFinding finding in CurrentWatchFindings(current))
        {
            if (previousKeys.Add(FindingKey(finding)))
            {
                traps.Add(LabrydorTrapFactory.WatchUnhealthy(nodeName, finding));
            }
        }
    }

    private static IReadOnlyList<HealthFinding> PreviousWatchFindings(HealthSnapshot snapshot)
        => CurrentWatchFindings(snapshot);

    private static IReadOnlyList<HealthFinding> CurrentWatchFindings(HealthSnapshot snapshot)
    {
        return snapshot.Components
            .SelectMany(component => component.Findings)
            .Where(finding => finding.Code is HealthFindingCodes.ReconciliationFailed or HealthFindingCodes.ReconciliationPending)
            .ToList();
    }

    private static string FindingKey(HealthFinding finding)
        => $"{finding.Code}:{finding.Target}";
}
