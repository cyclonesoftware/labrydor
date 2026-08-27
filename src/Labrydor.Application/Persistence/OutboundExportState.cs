namespace Labrydor.Application.Persistence;

public sealed record OutboundExportState(
    string StreamName,
    string CursorValue,
    DateTimeOffset UpdatedAtUtc,
    string? LastError);
