using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// The polling monitoring provider. It works on any path kind (local or UNC) and serves as the
/// deterministic, always-available fallback before Windows-native providers exist. Concrete
/// filesystem access stays here in infrastructure and never crosses the <see cref="IFilesystemMonitor"/>
/// contract.
/// </summary>
public sealed class PollingFilesystemMonitor : IFilesystemMonitor
{
    private readonly IDirectorySnapshotStore _snapshotStore;
    private readonly PollingMonitorOptions _options;
    private readonly IClock _clock;

    public PollingFilesystemMonitor(
        IDirectorySnapshotStore snapshotStore,
        PollingMonitorOptions options,
        IClock clock)
    {
        _snapshotStore = snapshotStore ?? throw new ArgumentNullException(nameof(snapshotStore));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public string Name => "Polling";

    public WatchMonitoringMode Mode => WatchMonitoringMode.Polling;

    public bool CanMonitor(MonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        // Polling has no platform or path-kind restriction; it is the universal fallback.
        return true;
    }

    public Task<IFilesystemMonitorSession> StartAsync(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();

        PollingScanCycle cycle = new(Name, target, sink, _snapshotStore, _options, _clock);
        PollingFilesystemMonitorSession session = new(
            cycle,
            target.WatchId,
            _options.Interval,
            cancellationToken);
        session.StartLoop();

        return Task.FromResult<IFilesystemMonitorSession>(session);
    }
}
