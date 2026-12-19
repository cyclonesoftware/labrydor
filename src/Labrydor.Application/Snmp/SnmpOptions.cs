namespace Labrydor.Application.Snmp;

/// <summary>
/// Local SNMP polling and trap settings. Community and SNMPv3 credentials are secret references
/// (<c>secret://name</c>), never inline values in logs or diagnostics.
/// </summary>
public sealed record SnmpOptions
{
    public bool Enabled { get; init; }

    public int ListenPort { get; init; } = 161;

    /// <summary>
    /// Privileged UDP ports (below 1024, including 161) are not bound unless this is set. Tests and
    /// default installs must leave it false so CI never waits on an SNMP bind that needs elevation.
    /// </summary>
    public bool AllowPrivilegedPort { get; init; }

    public SnmpVersionKind Version { get; init; } = SnmpVersionKind.V2c;

    public string? CommunitySecret { get; init; }

    public string? TrapHost { get; init; }

    public int TrapPort { get; init; } = 162;

    public string? V3User { get; init; }

    public string? V3AuthSecret { get; init; }

    public string? V3PrivSecret { get; init; }

    public string V3AuthProtocol { get; init; } = "SHA256";

    public string V3PrivProtocol { get; init; } = "AES";

    public bool TrapsEnabled => !string.IsNullOrWhiteSpace(TrapHost);
}
