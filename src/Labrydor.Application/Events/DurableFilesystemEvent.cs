using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public sealed record DurableFilesystemEvent(
    long Sequence,
    FilesystemEventId Id,
    WatchId WatchId,
    FilesystemEventKind Kind,
    string Path,
    string? PreviousPath,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset RecordedAtUtc,
    DurableFilesystemEventStatus Status,
    int Attempts,
    string? LastError);
