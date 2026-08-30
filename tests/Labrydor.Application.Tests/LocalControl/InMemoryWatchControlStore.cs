using Labrydor.Application.LocalControl;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.LocalControl;

internal sealed class InMemoryWatchControlStore : IWatchControlStore
{
    public Dictionary<WatchId, WatchControlState> States { get; } = new();

    public Task SetPausedAsync(WatchId watchId, bool paused, DateTimeOffset updatedAtUtc, CancellationToken cancellationToken)
    {
        States[watchId] = new WatchControlState(watchId, paused, updatedAtUtc);
        return Task.CompletedTask;
    }

    public Task<WatchControlState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
        => Task.FromResult(States.TryGetValue(watchId, out WatchControlState? state) ? state : null);

    public Task<IReadOnlyList<WatchControlState>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<WatchControlState>>(States.Values.ToList());
}
