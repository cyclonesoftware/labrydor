namespace Labrydor.Application.Events;

public sealed record FilesystemEventProcessingResult(
    int ClaimedCount,
    int ProcessedCount,
    int FailedCount);
