using Labrydor.Application.Configuration;
using Labrydor.Application.Health;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Tests.Configuration;
using Labrydor.Application.Tests.LocalControl;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class WatchSessionManagerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ApplyActiveConfigurationStartsASessionPerWatch()
    {
        Harness harness = new();
        WatchDefinition watchA = Watch("A");
        WatchDefinition watchB = Watch("B");
        await harness.ActivateAsync(1, watchA, watchB);

        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(2, harness.Monitor.StartCount);
        Assert.All(harness.Manager.GetSnapshots(), snapshot =>
        {
            Assert.False(snapshot.Paused);
            Assert.Equal(MonitorSessionState.Running, snapshot.SessionState);
            Assert.Null(snapshot.FaultCode);
        });
    }

    [Fact]
    public async Task PausedWatchesDoNotStartUntilResumed()
    {
        Harness harness = new();
        WatchDefinition watch = Watch("Incoming");
        await harness.Control.SetPausedAsync(watch.Id, true, Now, CancellationToken.None);
        await harness.ActivateAsync(1, watch);

        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(0, harness.Monitor.StartCount);
        WatchSessionSnapshot snapshot = Assert.Single(harness.Manager.GetSnapshots());
        Assert.True(snapshot.Paused);
        Assert.Null(snapshot.SessionState);

        await harness.Control.SetPausedAsync(watch.Id, false, Now, CancellationToken.None);
        await harness.Manager.ApplyResumeAsync(watch.Id, CancellationToken.None);

        Assert.Equal(1, harness.Monitor.StartCount);
        Assert.Equal(MonitorSessionState.Running, harness.Manager.GetSnapshots()[0].SessionState);
    }

    [Fact]
    public async Task PauseStopsOnlyTheTargetWatch()
    {
        Harness harness = new();
        WatchDefinition keep = Watch("Keep");
        WatchDefinition pause = Watch("Pause");
        await harness.ActivateAsync(1, keep, pause);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        FakeFilesystemMonitorSession keepSession = harness.Monitor.Sessions.Single(session => session.WatchId == keep.Id);
        FakeFilesystemMonitorSession pauseSession = harness.Monitor.Sessions.Single(session => session.WatchId == pause.Id);

        await harness.Manager.ApplyPauseAsync(pause.Id, CancellationToken.None);

        Assert.Equal(MonitorSessionState.Running, keepSession.State);
        Assert.Equal(MonitorSessionState.Paused, pauseSession.State);
        Assert.Equal(2, harness.Monitor.StartCount);
    }

    [Fact]
    public async Task UnchangedWatchesAreNotRestartedOnActivation()
    {
        Harness harness = new();
        WatchDefinition watch = Watch("Incoming");
        await harness.ActivateAsync(1, watch);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);
        FakeFilesystemMonitorSession first = Assert.Single(harness.Monitor.Sessions);

        WatchDefinition renamed = new(
            watch.Id,
            "Incoming-renamed",
            watch.RootPath,
            watch.MonitoringMode,
            watch.EventKinds,
            watch.WorkflowId,
            watch.Ownership,
            watch.Filters);
        await harness.ActivateAsync(2, renamed);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(1, harness.Monitor.StartCount);
        Assert.False(first.Disposed);
        Assert.Equal(MonitorSessionState.Running, first.State);
        Assert.Empty(harness.Continuity.Reports);
    }

    [Fact]
    public async Task ChangedWatchRestartsAndReportsLostContinuity()
    {
        Harness harness = new();
        WatchDefinition watch = Watch("Incoming", @"C:\Incoming");
        await harness.ActivateAsync(1, watch);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);
        FakeFilesystemMonitorSession first = Assert.Single(harness.Monitor.Sessions);

        WatchDefinition moved = new(
            watch.Id,
            watch.Name,
            @"D:\Incoming",
            watch.MonitoringMode,
            watch.EventKinds,
            watch.WorkflowId,
            watch.Ownership,
            watch.Filters);
        await harness.ActivateAsync(2, moved);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(2, harness.Monitor.StartCount);
        Assert.True(first.Disposed);
        Assert.Equal(MonitorSessionState.Stopped, first.State);
        MonitorContinuityReport report = Assert.Single(harness.Continuity.Reports);
        Assert.Equal(watch.Id, report.WatchId);
        Assert.Equal(MonitorContinuityStatus.Lost, report.Status);
        Assert.Contains("configuration change", report.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(@"D:\Incoming", harness.Manager.GetSnapshots()[0].RootPath);
    }

    [Fact]
    public async Task RemovedWatchStopsItsSession()
    {
        Harness harness = new();
        WatchDefinition keep = Watch("Keep");
        WatchDefinition drop = Watch("Drop");
        await harness.ActivateAsync(1, keep, drop);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);
        FakeFilesystemMonitorSession dropped = harness.Monitor.Sessions.Single(session => session.WatchId == drop.Id);

        await harness.ActivateAsync(2, keep);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.True(dropped.Disposed);
        Assert.Equal(keep.Id, Assert.Single(harness.Manager.GetSnapshots()).WatchId);
        Assert.Empty(harness.Continuity.Reports);
    }

    [Fact]
    public async Task MissingRootIsAHealthFindingAndDoesNotStartASession()
    {
        Harness harness = new() { RootExists = false };
        WatchDefinition watch = Watch("Missing", @"C:\DoesNotExist");
        await harness.ActivateAsync(1, watch);

        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(0, harness.Monitor.StartCount);
        WatchSessionSnapshot snapshot = Assert.Single(harness.Manager.GetSnapshots());
        Assert.Equal(HealthFindingCodes.WatchRootUnavailable, snapshot.FaultCode);
        Assert.Equal(MonitorContinuityStatus.Degraded, Assert.Single(harness.Continuity.Reports).Status);

        HealthComponentSnapshot health = await new WatchSessionHealthContributor(harness.Manager)
            .ContributeAsync(CancellationToken.None);
        Assert.Equal(OperationalStatus.Degraded, health.Status);
        Assert.Contains(health.Findings, finding => finding.Code == HealthFindingCodes.WatchRootUnavailable);
    }

    [Fact]
    public async Task ProviderSelectionFailureDoesNotCrashTheManager()
    {
        FakeFilesystemMonitor unusable = new(WatchMonitoringMode.Polling, canMonitor: _ => false);
        Harness harness = new(unusable);
        WatchDefinition watch = Watch("Incoming");
        await harness.ActivateAsync(1, watch);

        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        WatchSessionSnapshot snapshot = Assert.Single(harness.Manager.GetSnapshots());
        Assert.Equal(HealthFindingCodes.WatchProviderUnavailable, snapshot.FaultCode);
        Assert.Equal(0, unusable.StartCount);
    }

    [Fact]
    public async Task FileChangesFromAStartedSessionEnterTheDurableSink()
    {
        Harness harness = new();
        WatchDefinition watch = Watch("Incoming");
        await harness.ActivateAsync(1, watch);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);

        RawFilesystemChange change = new(
            watch.Id,
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            Now);
        await harness.Monitor.LastSession!.EmitChangeAsync(change, CancellationToken.None);

        Assert.Contains(harness.Events.Enqueued, evt => evt.Path == @"C:\Incoming\order.csv" && evt.WatchId == watch.Id);
    }

    private static WatchDefinition Watch(string name, string rootPath = @"C:\Incoming")
        => ConfigurationTestFactory.Watch(name: name, rootPath: rootPath, workflowId: WorkflowId.New());

    private sealed class Harness
    {
        public InMemoryConfigurationSource Source { get; } = new();

        public InMemoryWatchControlStore Control { get; } = new();

        public FakeFilesystemMonitor Monitor { get; }

        public RecordingFilesystemEventStore Events { get; } = new();

        public RecordingMonitorContinuityReporter Continuity { get; } = new();

        public WatchSessionManager Manager { get; }

        public bool RootExists { get; init; } = true;

        public Harness(FakeFilesystemMonitor? monitor = null)
        {
            Monitor = monitor ?? new FakeFilesystemMonitor(WatchMonitoringMode.Polling);
            Manager = new WatchSessionManager(
                Source,
                Control,
                new FilesystemMonitorSelector(new[] { Monitor }),
                new DurableRawFilesystemEventSink(Events, Continuity),
                new StubRootAccessor(this),
                new MutableClock(Now));
        }

        public async Task ActivateAsync(long version, params WatchDefinition[] watches)
        {
            ConfigurationPackage package = ConfigurationTestFactory.Package(version, watches);
            await Source.SaveStagedConfigurationAsync(new StagedConfiguration(package, Now), CancellationToken.None);
            await Source.PromoteStagedConfigurationAsync(new StagedConfiguration(package, Now), Now, CancellationToken.None);
        }

        private sealed class StubRootAccessor : IWatchRootAccessor
        {
            private readonly Harness _harness;

            public StubRootAccessor(Harness harness) => _harness = harness;

            public bool Exists(string rootPath) => _harness.RootExists;
        }
    }
}
