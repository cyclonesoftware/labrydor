using Labrydor.Application.Monitoring;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

public sealed class ReconciliationMonitorContinuityReporterTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task LostContinuityFromJournalWrapMarksWatchPending()
    {
        InMemoryWatchReconciliationStateStore store = new();
        ReconciliationMonitorContinuityReporter reporter = new(store);
        WatchId watchId = WatchId.New();

        await reporter.ReportAsync(
            new MonitorContinuityReport(watchId, MonitorContinuityStatus.Lost, "USN journal wrapped", Now),
            CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
        Assert.Equal("USN journal wrapped", state.Reason);
    }

    [Fact]
    public async Task DegradedContinuityFromNotificationOverflowMarksWatchPending()
    {
        InMemoryWatchReconciliationStateStore store = new();
        ReconciliationMonitorContinuityReporter reporter = new(store);
        WatchId watchId = WatchId.New();

        await reporter.ReportAsync(
            new MonitorContinuityReport(watchId, MonitorContinuityStatus.Degraded, "notification buffer overflow", Now),
            CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
    }

    [Fact]
    public async Task ContinuousReportDoesNotRequestReconciliation()
    {
        InMemoryWatchReconciliationStateStore store = new();
        ReconciliationMonitorContinuityReporter reporter = new(store);
        WatchId watchId = WatchId.New();

        await reporter.ReportAsync(
            new MonitorContinuityReport(watchId, MonitorContinuityStatus.Continuous, null, Now),
            CancellationToken.None);

        Assert.Null(await store.GetAsync(watchId, CancellationToken.None));
    }

    [Fact]
    public async Task ContinuousReportDoesNotClearAnExistingReconciliationRequirement()
    {
        InMemoryWatchReconciliationStateStore store = new();
        ReconciliationMonitorContinuityReporter reporter = new(store);
        WatchId watchId = WatchId.New();

        await reporter.ReportAsync(
            new MonitorContinuityReport(watchId, MonitorContinuityStatus.Lost, "lost", Now),
            CancellationToken.None);
        await reporter.ReportAsync(
            new MonitorContinuityReport(watchId, MonitorContinuityStatus.Continuous, null, Now.AddSeconds(5)),
            CancellationToken.None);

        // A provider recovering continuity must not mark the watch healthy; only reconciliation can.
        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
    }
}
