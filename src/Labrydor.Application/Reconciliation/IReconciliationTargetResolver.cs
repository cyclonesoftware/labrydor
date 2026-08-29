using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Resolves the reconciliation target for a watch id. Returns <see langword="null"/> when the watch
/// is not currently known (for example it is not in the active configuration), so the coordinator can
/// leave the reconciliation pending rather than failing it against a root it cannot determine.
/// </summary>
public interface IReconciliationTargetResolver
{
    Task<ReconciliationTarget?> ResolveAsync(WatchId watchId, CancellationToken cancellationToken);
}
