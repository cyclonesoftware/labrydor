using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

/// <summary>
/// In-memory monitoring provider for tests. It records the sink it was started with,
/// honors cancellation, and returns a controllable <see cref="FakeFilesystemMonitorSession"/>.
/// A capability predicate lets a test model a provider that only supports certain path kinds.
/// </summary>
internal sealed class FakeFilesystemMonitor : IFilesystemMonitor
{
    private readonly Func<MonitorTarget, bool> _canMonitor;

    public FakeFilesystemMonitor(
        WatchMonitoringMode mode,
        string? name = null,
        Func<MonitorTarget, bool>? canMonitor = null)
    {
        Mode = mode;
        Name = name ?? $"Fake:{mode}";
        _canMonitor = canMonitor ?? (_ => true);
    }

    public string Name { get; }

    public WatchMonitoringMode Mode { get; }

    public int StartCount { get; private set; }

    public Exception? StartException { get; set; }

    public List<FakeFilesystemMonitorSession> Sessions { get; } = new();

    public FakeFilesystemMonitorSession? LastSession { get; private set; }

    public bool CanMonitor(MonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return _canMonitor(target);
    }

    public Task<IFilesystemMonitorSession> StartAsync(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();

        if (StartException is not null)
        {
            throw StartException;
        }

        StartCount++;
        FakeFilesystemMonitorSession session = new(this, target, sink);
        Sessions.Add(session);
        LastSession = session;
        return Task.FromResult<IFilesystemMonitorSession>(session);
    }
}
