namespace Labrydor.Application.Snmp;

/// <summary>
/// Sends an SNMPv2c or SNMPv3 trap. Implementations must never log community strings or v3 secrets.
/// </summary>
public interface ISnmpTrapSender
{
    Task SendAsync(SnmpTrapRequest request, CancellationToken cancellationToken);
}
