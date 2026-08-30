namespace Labrydor.Application.Health;

/// <summary>
/// Builds a point-in-time local health snapshot. Neutral so a future Enterprise health export can
/// consume the same contract without depending on Local API types.
/// </summary>
public interface IHealthSnapshotProvider
{
    Task<HealthSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
}
