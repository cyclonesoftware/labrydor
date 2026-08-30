namespace Labrydor.Application.Snmp;

/// <summary>Used when SNMP polling is disabled.</summary>
public sealed class NoOpSnmpAgent : ISnmpAgent
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
