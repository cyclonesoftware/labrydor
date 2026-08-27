namespace Labrydor.Application.Persistence;

public sealed record AuditEvent(
    Guid Id,
    string Actor,
    string Action,
    string Target,
    string? PreviousValue,
    string? NewValue,
    DateTimeOffset RecordedAtUtc,
    string Source);
