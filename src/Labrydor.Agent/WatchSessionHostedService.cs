using Labrydor.Application.Monitoring;

namespace Labrydor.Agent;

/// <summary>
/// Stops monitor sessions when the Agent host shuts down. Startup is owned by <see cref="Worker"/>
/// after the event store has been migrated so sessions do not enqueue into an unready database.
/// </summary>
public sealed class WatchSessionHostedService : IHostedService
{
    private readonly IWatchSessionManager _sessions;

    public WatchSessionHostedService(IWatchSessionManager sessions)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => _sessions.StopAllAsync(cancellationToken);
}
