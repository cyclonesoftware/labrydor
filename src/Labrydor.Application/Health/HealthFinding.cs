using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>One discrete reason a health component is not fully healthy.</summary>
public sealed record HealthFinding(
    string Code,
    OperationalStatus Status,
    string Message,
    string? Target = null);
