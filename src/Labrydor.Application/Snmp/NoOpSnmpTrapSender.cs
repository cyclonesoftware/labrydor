namespace Labrydor.Application.Snmp;

/// <summary>Used when SNMP traps are not configured so callers can depend on <see cref="ISnmpTrapSender"/> unconditionally.</summary>
public sealed class NoOpSnmpTrapSender : ISnmpTrapSender
{
    public Task SendAsync(SnmpTrapRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.CompletedTask;
    }
}
