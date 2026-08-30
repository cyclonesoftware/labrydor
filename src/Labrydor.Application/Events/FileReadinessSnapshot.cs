namespace Labrydor.Application.Events;

public sealed record FileReadinessSnapshot(
    long Length,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset LastWriteAtUtc,
    bool HasExclusiveAccess);
