using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Orders <see cref="OperationalStatus"/> from healthiest to worst so an aggregate snapshot can take
/// the most severe contributor. Failed beats degraded; degraded beats warning; a reconciling watch is
/// worse than a paused one because the watch is not safely processing events.
/// </summary>
public static class HealthStatusRank
{
    public static int Rank(OperationalStatus status) => status switch
    {
        OperationalStatus.Failed => 70,
        OperationalStatus.Degraded => 60,
        OperationalStatus.Warning => 50,
        OperationalStatus.Reconciling => 40,
        OperationalStatus.Paused => 30,
        OperationalStatus.Offline => 20,
        OperationalStatus.Disabled => 10,
        OperationalStatus.Unknown => 5,
        OperationalStatus.Healthy => 0,
        _ => 5
    };

    public static OperationalStatus Worst(IEnumerable<OperationalStatus> statuses)
    {
        OperationalStatus worst = OperationalStatus.Healthy;

        foreach (OperationalStatus status in statuses)
        {
            if (Rank(status) > Rank(worst))
            {
                worst = status;
            }
        }

        return worst;
    }

    public static OperationalStatus Worst(OperationalStatus left, OperationalStatus right)
        => Rank(left) >= Rank(right) ? left : right;
}
