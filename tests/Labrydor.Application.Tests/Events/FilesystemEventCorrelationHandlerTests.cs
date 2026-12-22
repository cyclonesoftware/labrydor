using Labrydor.Application.Events;
using Labrydor.Application.Time;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Events;

public sealed class FilesystemEventCorrelationHandlerTests
{
    [Fact]
    public async Task HandleAsyncCreatesPendingLogicalEventWithRawTraceability()
    {
        MutableClock clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
        InMemoryLogicalFilesystemEventStore store = new();
        FilesystemEventCorrelationHandler handler = CreateHandler(
            store,
            clock,
            readinessOptions: new FileReadinessOptions { InitialDelay = TimeSpan.FromSeconds(5) });
        DurableFilesystemEvent rawEvent = CreateRawEvent(clock.UtcNow, FilesystemEventKind.FileCreated);

        await handler.HandleAsync(rawEvent, CancellationToken.None);

        LogicalFilesystemEvent logicalEvent = Assert.Single(store.Events.Values);
        Assert.Equal(rawEvent.Id, logicalEvent.RawEventId);
        Assert.Equal(rawEvent.WatchId, logicalEvent.WatchId);
        Assert.Equal(FilesystemEventKind.FileCreated, logicalEvent.Kind);
        Assert.Equal(LogicalFilesystemEventStatus.Pending, logicalEvent.Status);
        Assert.Equal(clock.UtcNow.AddSeconds(5), logicalEvent.ReadyAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(logicalEvent.CorrelationId));
        Assert.Equal(new[] { rawEvent.Id }, store.SourceRawEventIds[logicalEvent.Id]);
    }

    [Fact]
    public async Task HandleAsyncCoalescesDuplicateRawEventsWithinPendingCorrelation()
    {
        MutableClock clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
        InMemoryLogicalFilesystemEventStore store = new();
        FilesystemEventCorrelationHandler handler = CreateHandler(store, clock);
        WatchId watchId = WatchId.New();
        DurableFilesystemEvent created = CreateRawEvent(clock.UtcNow, FilesystemEventKind.FileCreated, watchId);
        DurableFilesystemEvent modified = CreateRawEvent(clock.UtcNow.AddMilliseconds(250), FilesystemEventKind.FileModified, watchId);

        await handler.HandleAsync(created, CancellationToken.None);
        await handler.HandleAsync(modified, CancellationToken.None);

        LogicalFilesystemEvent logicalEvent = Assert.Single(store.Events.Values);
        Assert.Equal(FilesystemEventKind.FileCreated, logicalEvent.Kind);
        Assert.Equal(modified.Id, logicalEvent.RawEventId);
        Assert.Equal(modified.ObservedAtUtc, logicalEvent.ObservedAtUtc);
        Assert.Equal(new[] { created.Id, modified.Id }, store.SourceRawEventIds[logicalEvent.Id]);
    }

    [Fact]
    public async Task HandleAsyncPreservesRenamePreviousPath()
    {
        MutableClock clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
        InMemoryLogicalFilesystemEventStore store = new();
        FilesystemEventCorrelationHandler handler = CreateHandler(store, clock);
        DurableFilesystemEvent rawEvent = CreateRawEvent(
            clock.UtcNow,
            FilesystemEventKind.FileRenamed,
            previousPath: @"C:\Incoming\order.tmp");

        await handler.HandleAsync(rawEvent, CancellationToken.None);

        LogicalFilesystemEvent logicalEvent = Assert.Single(store.Events.Values);
        Assert.Equal(FilesystemEventKind.FileRenamed, logicalEvent.Kind);
        Assert.Equal(@"C:\Incoming\order.tmp", logicalEvent.PreviousPath);
    }

    [Fact]
    public async Task HandleAsyncPreservesFileRenamedWhenFollowedByModified()
    {
        MutableClock clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
        InMemoryLogicalFilesystemEventStore store = new();
        FilesystemEventCorrelationHandler handler = CreateHandler(store, clock);
        WatchId watchId = WatchId.New();
        DurableFilesystemEvent renamed = CreateRawEvent(
            clock.UtcNow,
            FilesystemEventKind.FileRenamed,
            watchId,
            previousPath: @"C:\Incoming\run.tmp");
        DurableFilesystemEvent modified = CreateRawEvent(
            clock.UtcNow.AddMilliseconds(250),
            FilesystemEventKind.FileModified,
            watchId);

        await handler.HandleAsync(renamed, CancellationToken.None);
        await handler.HandleAsync(modified, CancellationToken.None);

        LogicalFilesystemEvent logicalEvent = Assert.Single(store.Events.Values);
        Assert.Equal(FilesystemEventKind.FileRenamed, logicalEvent.Kind);
        Assert.Equal(@"C:\Incoming\run.tmp", logicalEvent.PreviousPath);
    }

    private static FilesystemEventCorrelationHandler CreateHandler(
        InMemoryLogicalFilesystemEventStore store,
        MutableClock clock,
        EventCorrelationOptions? correlationOptions = null,
        FileReadinessOptions? readinessOptions = null)
    {
        return new FilesystemEventCorrelationHandler(
            store,
            clock,
            correlationOptions ?? new EventCorrelationOptions { DebounceWindow = TimeSpan.FromSeconds(2) },
            readinessOptions ?? new FileReadinessOptions { InitialDelay = TimeSpan.Zero });
    }

    private static DurableFilesystemEvent CreateRawEvent(
        DateTimeOffset observedAtUtc,
        FilesystemEventKind kind,
        WatchId? watchId = null,
        string? previousPath = null)
    {
        return new DurableFilesystemEvent(
            1,
            FilesystemEventId.New(),
            watchId ?? WatchId.New(),
            kind,
            @"C:\Incoming\order.csv",
            previousPath,
            observedAtUtc,
            observedAtUtc,
            DurableFilesystemEventStatus.Processing,
            1,
            null);
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
