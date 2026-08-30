using Labrydor.Application.Health;
using Microsoft.Extensions.Logging;

namespace Labrydor.Application.Snmp;

/// <summary>
/// Evaluates local health and sends SNMP traps on meaningful transitions. Trap transport failures are
/// logged and swallowed so observability cannot take down the Agent loop.
/// </summary>
public sealed class HealthTrapPublisher
{
    private readonly IHealthSnapshotProvider _health;
    private readonly ISnmpTrapSender _trapSender;
    private readonly ILogger<HealthTrapPublisher> _logger;
    private readonly object _gate = new();
    private HealthSnapshot? _last;

    public HealthTrapPublisher(
        IHealthSnapshotProvider health,
        ISnmpTrapSender trapSender,
        ILogger<HealthTrapPublisher> logger)
    {
        _health = health ?? throw new ArgumentNullException(nameof(health));
        _trapSender = trapSender ?? throw new ArgumentNullException(nameof(trapSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task PublishIfChangedAsync(CancellationToken cancellationToken)
    {
        HealthSnapshot current = await _health.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);

        HealthSnapshot? previous;
        lock (_gate)
        {
            previous = _last;
            _last = current;
        }

        IReadOnlyList<SnmpTrapRequest> traps = HealthTrapDiffer.Diff(current.NodeName, previous, current);
        foreach (SnmpTrapRequest trap in traps)
        {
            try
            {
                await _trapSender.SendAsync(trap, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(
                    exception,
                    "Failed to send SNMP trap {TrapName} for node {NodeName} with status {Status}",
                    trap.TrapName,
                    trap.NodeName,
                    trap.Status);
            }
        }
    }
}
