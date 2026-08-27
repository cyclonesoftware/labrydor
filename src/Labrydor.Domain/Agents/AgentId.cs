using Labrydor.Domain.Common;

namespace Labrydor.Domain.Agents;

/// <summary>
/// Stable, unique identity for a local Agent runtime.
/// </summary>
/// <remarks>
/// Agent identity must not rely solely on hostname, IP address, or MAC address, because
/// those can be duplicated when a system is cloned. A generated value provides an identity
/// that survives restarts and can later be replaced or revoked during Enterprise enrollment.
/// </remarks>
public readonly record struct AgentId
{
    public AgentId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static AgentId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
