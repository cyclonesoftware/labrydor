using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public sealed record LogicalFilesystemEvent(
    LogicalFilesystemEventId Id,
    FilesystemEventId? RawEventId,
    WatchId WatchId,
    FilesystemEventKind Kind,
    string Path,
    string? PreviousPath,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset ReadyAtUtc,
    LogicalFilesystemEventStatus Status,
    string? CorrelationKey);
