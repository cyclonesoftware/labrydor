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
    string? CorrelationKey,
    string? CorrelationId = null,
    DateTimeOffset? ReadinessCheckedAtUtc = null,
    long? ReadinessObservedLength = null,
    DateTimeOffset? ReadinessObservedLastWriteUtc = null,
    int ReadinessAttempts = 0,
    string? ReadinessLastError = null);
