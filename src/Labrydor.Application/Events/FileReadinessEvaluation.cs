namespace Labrydor.Application.Events;

public sealed record FileReadinessEvaluation(
    bool IsReady,
    DateTimeOffset NextCheckAtUtc,
    DateTimeOffset CheckedAtUtc,
    long? ObservedLength,
    DateTimeOffset? ObservedLastWriteAtUtc,
    string? Reason);
