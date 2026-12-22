using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Tests.Workflows;
using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Events;

public sealed class LogicalFilesystemEventReadinessProcessorTests
{
    [Fact]
    public async Task ProcessDueAsyncDefersFileUntilSizeIsStable()
    {
        MutableClock clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
        InMemoryLogicalFilesystemEventStore store = new();
        FakeFileReadinessProbe probe = new();
        LogicalFilesystemEvent logicalEvent = PendingFileEvent(clock.UtcNow.AddSeconds(-10), clock.UtcNow.AddSeconds(-1));
        store.Events.Add(logicalEvent.Id, logicalEvent);
        probe.Snapshots[logicalEvent.Path] = new FileReadinessSnapshot(
            100,
            clock.UtcNow.AddSeconds(-10),
            clock.UtcNow.AddSeconds(-5),
            HasExclusiveAccess: true);
        LogicalFilesystemEventReadinessProcessor processor = CreateProcessor(store, probe, clock);

        LogicalFilesystemEventReadinessResult first = await processor.ProcessDueAsync(clock.UtcNow, 10, CancellationToken.None);

        Assert.Equal(1, first.CheckedCount);
        Assert.Equal(0, first.ReadyCount);
        Assert.Equal(1, first.DeferredCount);
        LogicalFilesystemEvent deferred = store.Events[logicalEvent.Id];
        Assert.Equal(LogicalFilesystemEventStatus.Pending, deferred.Status);
        Assert.Equal(100, deferred.ReadinessObservedLength);
        Assert.Equal(clock.UtcNow.AddSeconds(2), deferred.ReadyAtUtc);

        clock.UtcNow = clock.UtcNow.AddSeconds(2);

        LogicalFilesystemEventReadinessResult second = await processor.ProcessDueAsync(clock.UtcNow, 10, CancellationToken.None);

        Assert.Equal(1, second.CheckedCount);
        Assert.Equal(1, second.ReadyCount);
        Assert.Equal(LogicalFilesystemEventStatus.Ready, store.Events[logicalEvent.Id].Status);
    }

    [Fact]
    public async Task ProcessDueAsyncResumesPendingReadinessAfterRestart()
    {
        DateTimeOffset now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);
        MutableClock clock = new(now);
        FakeFileReadinessProbe probe = new();
        LogicalFilesystemEvent pendingFromPreviousRun = PendingFileEvent(now.AddSeconds(-10), now.AddSeconds(-1)) with
        {
            ReadinessCheckedAtUtc = now.AddSeconds(-3),
            ReadinessObservedLength = 100,
            ReadinessObservedLastWriteUtc = now.AddSeconds(-5),
            ReadinessAttempts = 1
        };
        InMemoryLogicalFilesystemEventStore recreatedStore = new();
        recreatedStore.Events.Add(pendingFromPreviousRun.Id, pendingFromPreviousRun);
        probe.Snapshots[pendingFromPreviousRun.Path] = new FileReadinessSnapshot(
            100,
            now.AddSeconds(-10),
            now.AddSeconds(-5),
            HasExclusiveAccess: true);
        LogicalFilesystemEventReadinessProcessor processor = CreateProcessor(recreatedStore, probe, clock);

        LogicalFilesystemEventReadinessResult result = await processor.ProcessDueAsync(now, 10, CancellationToken.None);

        Assert.Equal(1, result.ReadyCount);
        Assert.Equal(LogicalFilesystemEventStatus.Ready, recreatedStore.Events[pendingFromPreviousRun.Id].Status);
    }

    [Fact]
    public async Task EvaluateAsyncDefersFileWithoutExclusiveAccessWhenConfigured()
    {
        DateTimeOffset now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);
        MutableClock clock = new(now);
        FakeFileReadinessProbe probe = new();
        LogicalFilesystemEvent logicalEvent = PendingFileEvent(now.AddSeconds(-10), now.AddSeconds(-1));
        probe.Snapshots[logicalEvent.Path] = new FileReadinessSnapshot(
            100,
            now.AddSeconds(-10),
            now.AddSeconds(-5),
            HasExclusiveAccess: false);
        FileReadinessEvaluator evaluator = new(
            probe,
            clock,
            new FileReadinessOptions
            {
                InitialDelay = TimeSpan.Zero,
                StableSizeInterval = TimeSpan.Zero,
                QuietPeriod = TimeSpan.Zero,
                RequireExclusiveAccess = true
            },
            new EventCorrelationOptions { ReadinessRetryInterval = TimeSpan.FromSeconds(3) });

        FileReadinessEvaluation evaluation = await evaluator.EvaluateAsync(logicalEvent, CancellationToken.None);

        Assert.False(evaluation.IsReady);
        Assert.Equal(now.AddSeconds(3), evaluation.NextCheckAtUtc);
    }

    [Fact]
    public async Task ProcessDueAsyncRequiresExclusiveAccessWhenWatchIncludesFileDone()
    {
        DateTimeOffset now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);
        MutableClock clock = new(now);
        InMemoryLogicalFilesystemEventStore store = new();
        FakeFileReadinessProbe probe = new();
        WatchId watchId = WatchId.New();
        WorkflowTestConfiguration config = new();
        WorkflowId workflowId = WorkflowId.New();
        config.Set(WorkflowTestConfiguration.Configuration(
            new WatchDefinition(
                watchId,
                "NI Stream",
                @"C:\Incoming",
                WatchMonitoringMode.Automatic,
                new[] { FilesystemEventKind.FileDone },
                workflowId,
                ConfigurationObjectOwnership.LocalOwned),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile))));

        LogicalFilesystemEvent logicalEvent = PendingFileEvent(now.AddSeconds(-10), now.AddSeconds(-1)) with
        {
            WatchId = watchId
        };
        store.Events.Add(logicalEvent.Id, logicalEvent);
        probe.Snapshots[logicalEvent.Path] = new FileReadinessSnapshot(
            100,
            now.AddSeconds(-10),
            now.AddSeconds(-5),
            HasExclusiveAccess: false);

        FileReadinessEvaluator evaluator = new(
            probe,
            clock,
            new FileReadinessOptions
            {
                InitialDelay = TimeSpan.Zero,
                StableSizeInterval = TimeSpan.Zero,
                QuietPeriod = TimeSpan.Zero,
                RequireExclusiveAccess = false
            },
            new EventCorrelationOptions { ReadinessRetryInterval = TimeSpan.FromSeconds(1) });
        LogicalFilesystemEventReadinessProcessor processor = new(store, evaluator, config);

        LogicalFilesystemEventReadinessResult lockedResult = await processor.ProcessDueAsync(clock.UtcNow, 10, CancellationToken.None);

        Assert.Equal(0, lockedResult.ReadyCount);
        Assert.Equal(1, lockedResult.DeferredCount);
        Assert.Equal("File is still locked by another process.", store.Events[logicalEvent.Id].ReadinessLastError);

        clock.UtcNow = clock.UtcNow.AddSeconds(1);
        probe.Snapshots[logicalEvent.Path] = new FileReadinessSnapshot(
            200,
            now.AddSeconds(-10),
            now.AddSeconds(-1),
            HasExclusiveAccess: true);

        LogicalFilesystemEventReadinessResult releasedResult = await processor.ProcessDueAsync(clock.UtcNow, 10, CancellationToken.None);

        Assert.Equal(1, releasedResult.ReadyCount);
        Assert.Equal(LogicalFilesystemEventStatus.Ready, store.Events[logicalEvent.Id].Status);
    }

    private static LogicalFilesystemEventReadinessProcessor CreateProcessor(
        InMemoryLogicalFilesystemEventStore store,
        FakeFileReadinessProbe probe,
        MutableClock clock)
    {
        FileReadinessEvaluator evaluator = new(
            probe,
            clock,
            new FileReadinessOptions
            {
                InitialDelay = TimeSpan.Zero,
                StableSizeInterval = TimeSpan.FromSeconds(2),
                QuietPeriod = TimeSpan.Zero
            },
            new EventCorrelationOptions { ReadinessRetryInterval = TimeSpan.FromSeconds(1) });

        return new LogicalFilesystemEventReadinessProcessor(store, evaluator);
    }

    private static LogicalFilesystemEvent PendingFileEvent(
        DateTimeOffset observedAtUtc,
        DateTimeOffset readyAtUtc)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();

        return new LogicalFilesystemEvent(
            id,
            FilesystemEventId.New(),
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            observedAtUtc,
            readyAtUtc,
            LogicalFilesystemEventStatus.Pending,
            @"C:\INCOMING\ORDER.CSV",
            id.ToString());
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; set; }
    }

    private sealed class FakeFileReadinessProbe : IFileReadinessProbe
    {
        public Dictionary<string, FileReadinessSnapshot> Snapshots { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<FileReadinessSnapshot?> TryGetSnapshotAsync(
            string path,
            bool requireExclusiveAccess,
            CancellationToken cancellationToken)
        {
            Snapshots.TryGetValue(path, out FileReadinessSnapshot? snapshot);
            return Task.FromResult(snapshot);
        }
    }
}
