using Labrydor.Application.Snmp;

namespace Labrydor.Agent;

/// <summary>Hosts the local SNMP polling listener for the Agent process lifetime.</summary>
public sealed class SnmpAgentHostedService : IHostedService
{
    private readonly ISnmpAgent _agent;

    public SnmpAgentHostedService(ISnmpAgent agent)
    {
        _agent = agent ?? throw new ArgumentNullException(nameof(agent));
    }

    public Task StartAsync(CancellationToken cancellationToken) => _agent.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => _agent.StopAsync(cancellationToken);
}
