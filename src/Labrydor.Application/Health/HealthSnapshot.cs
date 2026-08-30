using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Aggregated local operational health for one Agent. Overall status is the worst component status;
/// queue pressure is first-class so SNMP and the Local API can warn before the queue is a failure.
/// </summary>
public sealed record HealthSnapshot(
    string NodeName,
    string Version,
    OperationalStatus Status,
    QueuePressureLevel QueuePressure,
    DateTimeOffset ObservedAtUtc,
    IReadOnlyList<HealthComponentSnapshot> Components);
