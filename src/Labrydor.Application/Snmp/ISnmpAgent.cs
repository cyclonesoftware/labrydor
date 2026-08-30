namespace Labrydor.Application.Snmp;

/// <summary>Local SNMP polling listener. Start/stop is owned by the Agent host.</summary>
public interface ISnmpAgent
{
    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}
