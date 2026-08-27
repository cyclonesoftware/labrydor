namespace Labrydor.Application.Events;

public sealed record FilesystemEventStoreSummary(
    long PendingCount,
    long ProcessingCount,
    long ProcessedCount,
    long FailedCount);
