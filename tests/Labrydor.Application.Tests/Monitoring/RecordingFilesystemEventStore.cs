using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

/// <summary>
/// Minimal <see cref="IFilesystemEventStore"/> that records enqueued events so the durable
/// sink wiring can be asserted without a real database.
/// </summary>
internal sealed class RecordingFilesystemEventStore : IFilesystemEventStore
{
    private long _sequence;

    public Task<int> RecoverProcessingAsync(CancellationToken cancellationToken) => Task.FromResult(0);

    public List<NewFilesystemEvent> Enqueued { get; } = new();

    public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<DurableFilesystemEvent> EnqueueAsync(
        NewFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filesystemEvent);
        Enqueued.Add(filesystemEvent);

        DateTimeOffset now = DateTimeOffset.UnixEpoch;
        DurableFilesystemEvent durable = new(
            ++_sequence,
            FilesystemEventId.New(),
            filesystemEvent.WatchId,
            filesystemEvent.Kind,
            filesystemEvent.Path,
            filesystemEvent.PreviousPath,
            filesystemEvent.ObservedAtUtc,
            now,
            DurableFilesystemEventStatus.Pending,
            0,
            null);

        return Task.FromResult(durable);
    }

    public Task<IReadOnlyList<DurableFilesystemEvent>> GetPendingAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(Array.Empty<DurableFilesystemEvent>());

    public Task<IReadOnlyList<DurableFilesystemEvent>> ClaimPendingAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(Array.Empty<DurableFilesystemEvent>());

    public Task MarkProcessedAsync(FilesystemEventId eventId, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task MarkFailedAsync(FilesystemEventId eventId, string error, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task<FilesystemEventStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
        => Task.FromResult(new FilesystemEventStoreSummary(Enqueued.Count, 0, 0, 0));

    public Task<DurableFilesystemEvent?> GetAsync(FilesystemEventId eventId, CancellationToken cancellationToken)
        => Task.FromResult<DurableFilesystemEvent?>(null);

    public Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(Array.Empty<DurableFilesystemEvent>());

    public Task<HistoryPage<DurableFilesystemEvent>> QueryAsync(
        RawEventHistoryQuery query,
        CancellationToken cancellationToken)
        => Task.FromResult(new HistoryPage<DurableFilesystemEvent>(Array.Empty<DurableFilesystemEvent>(), 1, query.PageSize, false));
}
