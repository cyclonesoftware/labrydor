using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

/// <summary>
/// A controllable monitor session. Tests drive it directly by simulating provider
/// notifications (<see cref="EmitChangeAsync"/>) and continuity signals
/// (<see cref="ReportContinuityAsync"/>), which flow through the real sink under test.
/// </summary>
internal sealed class FakeFilesystemMonitorSession : IFilesystemMonitorSession
{
    private readonly FakeFilesystemMonitor _monitor;
    private readonly MonitorTarget _target;
    private readonly IRawFilesystemEventSink _sink;

    private MonitorContinuityStatus _continuity = MonitorContinuityStatus.Continuous;
    private long _observedEventCount;
    private DateTimeOffset? _lastEventAtUtc;
    private string? _faultReason;

    public FakeFilesystemMonitorSession(
        FakeFilesystemMonitor monitor,
        MonitorTarget target,
        IRawFilesystemEventSink sink)
    {
        _monitor = monitor;
        _target = target;
        _sink = sink;
        State = MonitorSessionState.Running;
    }

    public WatchId WatchId => _target.WatchId;

    public MonitorSessionState State { get; private set; }

    public bool Disposed { get; private set; }

    /// <summary>Simulates a provider notification callback pushing one raw change to the sink.</summary>
    public async Task EmitChangeAsync(RawFilesystemChange change, CancellationToken cancellationToken)
    {
        await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
        _observedEventCount++;
        _lastEventAtUtc = change.ObservedAtUtc;
    }

    /// <summary>Simulates the provider raising a continuity signal to the sink.</summary>
    public async Task ReportContinuityAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        _continuity = report.Status;

        if (report.Status is MonitorContinuityStatus.Lost or MonitorContinuityStatus.Degraded)
        {
            _faultReason = report.Reason;
        }

        await _sink.ReportContinuityAsync(report, cancellationToken).ConfigureAwait(false);
    }

    public Task PauseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State = MonitorSessionState.Paused;
        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State = MonitorSessionState.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State = MonitorSessionState.Stopped;
        return Task.CompletedTask;
    }

    public MonitorHealthSnapshot GetHealthSnapshot()
        => new(
            WatchId,
            _monitor.Name,
            State,
            _continuity,
            _observedEventCount,
            _lastEventAtUtc,
            _faultReason,
            _lastEventAtUtc ?? DateTimeOffset.UnixEpoch);

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        State = MonitorSessionState.Stopped;
        return ValueTask.CompletedTask;
    }
}
