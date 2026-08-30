using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>The contribution of a single health source (queue, watches, workflows, and so on).</summary>
public sealed record HealthComponentSnapshot(
    string Name,
    OperationalStatus Status,
    string Summary,
    IReadOnlyList<HealthFinding> Findings,
    IReadOnlyDictionary<string, long> Metrics)
{
    public static HealthComponentSnapshot Healthy(string name, string summary, IReadOnlyDictionary<string, long>? metrics = null)
        => new(name, OperationalStatus.Healthy, summary, Array.Empty<HealthFinding>(), metrics ?? EmptyMetrics);

    private static readonly IReadOnlyDictionary<string, long> EmptyMetrics = new Dictionary<string, long>(0);
}
