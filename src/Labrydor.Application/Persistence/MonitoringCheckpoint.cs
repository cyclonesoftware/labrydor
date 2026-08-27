using Labrydor.Domain.Watches;

namespace Labrydor.Application.Persistence;

public sealed record MonitoringCheckpoint(
    WatchId WatchId,
    string Provider,
    string CheckpointKind,
    string CheckpointValue,
    DateTimeOffset UpdatedAtUtc);
