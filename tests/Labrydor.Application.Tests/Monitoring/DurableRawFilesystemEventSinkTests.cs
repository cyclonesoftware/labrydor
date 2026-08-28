using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class DurableRawFilesystemEventSinkTests
{
    [Fact]
    public async Task EnqueueAdaptsRawChangeIntoDurableQueue()
    {
        RecordingFilesystemEventStore store = new();
        RecordingMonitorContinuityReporter reporter = new();
        DurableRawFilesystemEventSink sink = new(store, reporter);

        WatchId watchId = WatchId.New();
        DateTimeOffset observedAt = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);
        RawFilesystemChange change = new(
            watchId,
            FilesystemEventKind.FileRenamed,
            @"  C:\Incoming\new.csv  ",
            @"  C:\Incoming\old.csv  ",
            observedAt);

        await sink.EnqueueAsync(change, CancellationToken.None);

        NewFilesystemEvent enqueued = Assert.Single(store.Enqueued);
        Assert.Equal(watchId, enqueued.WatchId);
        Assert.Equal(FilesystemEventKind.FileRenamed, enqueued.Kind);
        Assert.Equal(@"C:\Incoming\new.csv", enqueued.Path);
        Assert.Equal(@"C:\Incoming\old.csv", enqueued.PreviousPath);
        Assert.Equal(observedAt, enqueued.ObservedAtUtc);
        Assert.Empty(reporter.Reports);
    }

    [Fact]
    public async Task ReportContinuityForwardsToReporterWithoutEnqueuing()
    {
        RecordingFilesystemEventStore store = new();
        RecordingMonitorContinuityReporter reporter = new();
        DurableRawFilesystemEventSink sink = new(store, reporter);

        MonitorContinuityReport report = new(
            WatchId.New(),
            MonitorContinuityStatus.Lost,
            "USN journal wrapped",
            new DateTimeOffset(2026, 8, 27, 12, 5, 0, TimeSpan.Zero));

        await sink.ReportContinuityAsync(report, CancellationToken.None);

        Assert.Empty(store.Enqueued);
        MonitorContinuityReport forwarded = Assert.Single(reporter.Reports);
        Assert.Equal(MonitorContinuityStatus.Lost, forwarded.Status);
        Assert.Equal("USN journal wrapped", forwarded.Reason);
    }

    [Fact]
    public void ConstructorRejectsNullDependencies()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DurableRawFilesystemEventSink(null!, new NoOpMonitorContinuityReporter()));
        Assert.Throws<ArgumentNullException>(() =>
            new DurableRawFilesystemEventSink(new RecordingFilesystemEventStore(), null!));
    }
}
