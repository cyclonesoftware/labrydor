using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class FilesystemMonitorSessionTests
{
    [Fact]
    public async Task StartThrowsWhenCancellationIsAlreadyRequested()
    {
        FakeFilesystemMonitor monitor = new(WatchMonitoringMode.Polling);
        DurableRawFilesystemEventSink sink = new(
            new RecordingFilesystemEventStore(),
            new NoOpMonitorContinuityReporter());
        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            monitor.StartAsync(CreateTarget(), sink, cts.Token));
        Assert.Equal(0, monitor.StartCount);
    }

    [Fact]
    public async Task SessionMovesThroughPauseResumeStopLifecycle()
    {
        FakeFilesystemMonitor monitor = new(WatchMonitoringMode.Polling);
        DurableRawFilesystemEventSink sink = new(
            new RecordingFilesystemEventStore(),
            new NoOpMonitorContinuityReporter());

        await using IFilesystemMonitorSession session =
            await monitor.StartAsync(CreateTarget(), sink, CancellationToken.None);

        Assert.Equal(MonitorSessionState.Running, session.State);

        await session.PauseAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Paused, session.State);

        await session.ResumeAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Running, session.State);

        await session.StopAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Stopped, session.State);
    }

    [Fact]
    public async Task NotificationsEnqueueRawEventsAndUpdateHealth()
    {
        RecordingFilesystemEventStore store = new();
        FakeFilesystemMonitor monitor = new(WatchMonitoringMode.Polling);
        DurableRawFilesystemEventSink sink = new(store, new NoOpMonitorContinuityReporter());
        MonitorTarget target = CreateTarget();

        await using IFilesystemMonitorSession session =
            await monitor.StartAsync(target, sink, CancellationToken.None);
        FakeFilesystemMonitorSession fakeSession = Assert.IsType<FakeFilesystemMonitorSession>(session);

        DateTimeOffset observedAt = new(2026, 8, 27, 9, 30, 0, TimeSpan.Zero);
        await fakeSession.EmitChangeAsync(
            new RawFilesystemChange(target.WatchId, FilesystemEventKind.FileCreated, @"C:\Incoming\a.csv", null, observedAt),
            CancellationToken.None);

        Assert.Single(store.Enqueued);

        MonitorHealthSnapshot health = session.GetHealthSnapshot();
        Assert.Equal(target.WatchId, health.WatchId);
        Assert.Equal(monitor.Name, health.Provider);
        Assert.Equal(MonitorSessionState.Running, health.State);
        Assert.Equal(MonitorContinuityStatus.Continuous, health.Continuity);
        Assert.Equal(1, health.ObservedEventCount);
        Assert.Equal(observedAt, health.LastEventAtUtc);
    }

    [Fact]
    public async Task ContinuityFailureIsPropagatedThroughSinkAndHealth()
    {
        RecordingFilesystemEventStore store = new();
        RecordingMonitorContinuityReporter reporter = new();
        FakeFilesystemMonitor monitor = new(WatchMonitoringMode.Polling);
        DurableRawFilesystemEventSink sink = new(store, reporter);
        MonitorTarget target = CreateTarget();

        await using IFilesystemMonitorSession session =
            await monitor.StartAsync(target, sink, CancellationToken.None);
        FakeFilesystemMonitorSession fakeSession = Assert.IsType<FakeFilesystemMonitorSession>(session);

        MonitorContinuityReport report = new(
            target.WatchId,
            MonitorContinuityStatus.Lost,
            "notification buffer overflow",
            new DateTimeOffset(2026, 8, 27, 9, 45, 0, TimeSpan.Zero));
        await fakeSession.ReportContinuityAsync(report, CancellationToken.None);

        MonitorContinuityReport forwarded = Assert.Single(reporter.Reports);
        Assert.Equal(MonitorContinuityStatus.Lost, forwarded.Status);

        MonitorHealthSnapshot health = session.GetHealthSnapshot();
        Assert.Equal(MonitorContinuityStatus.Lost, health.Continuity);
        Assert.Equal("notification buffer overflow", health.FaultReason);
    }

    [Fact]
    public async Task DisposeStopsSession()
    {
        FakeFilesystemMonitor monitor = new(WatchMonitoringMode.Polling);
        DurableRawFilesystemEventSink sink = new(
            new RecordingFilesystemEventStore(),
            new NoOpMonitorContinuityReporter());

        FakeFilesystemMonitorSession session = Assert.IsType<FakeFilesystemMonitorSession>(
            await monitor.StartAsync(CreateTarget(), sink, CancellationToken.None));

        await session.DisposeAsync();

        Assert.True(session.Disposed);
        Assert.Equal(MonitorSessionState.Stopped, session.State);
    }

    private static MonitorTarget CreateTarget()
        => new(
            WatchId.New(),
            @"C:\Incoming",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated });
}
