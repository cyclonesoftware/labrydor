namespace Labrydor.Application.Events;

public sealed record LogicalFilesystemEventReadinessResult(
    int CheckedCount,
    int ReadyCount,
    int DeferredCount,
    int FailedCount);
