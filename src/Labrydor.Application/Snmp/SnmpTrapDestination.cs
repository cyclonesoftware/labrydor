namespace Labrydor.Application.Snmp;

/// <summary>
/// Optional per-trap destination. When omitted, the sender uses the Agent's configured trap target.
/// Secret fields are <c>secret://name</c> references, not the secret values themselves.
/// </summary>
public sealed record SnmpTrapDestination(
    string Host,
    int Port,
    SnmpVersionKind Version,
    string? CommunitySecret,
    string? V3User,
    string? V3AuthSecret,
    string? V3PrivSecret,
    string? V3AuthProtocol,
    string? V3PrivProtocol);
