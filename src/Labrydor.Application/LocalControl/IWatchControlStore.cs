using Labrydor.Domain.Watches;

namespace Labrydor.Application.LocalControl;

/// <summary>Durable pause/resume state for watches, so an operator's pause survives an Agent restart.</summary>
public interface IWatchControlStore
{
    Task SetPausedAsync(WatchId watchId, bool paused, DateTimeOffset updatedAtUtc, CancellationToken cancellationToken);

    Task<WatchControlState?> GetAsync(WatchId watchId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WatchControlState>> GetAllAsync(CancellationToken cancellationToken);
}
