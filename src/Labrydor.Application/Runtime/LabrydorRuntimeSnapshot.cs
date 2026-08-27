using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Runtime;

public sealed record LabrydorRuntimeSnapshot(
    string ProductName,
    string NodeName,
    NodeComponent Components,
    OperationalStatus Status,
    string Version,
    DateTimeOffset ObservedAtUtc);
