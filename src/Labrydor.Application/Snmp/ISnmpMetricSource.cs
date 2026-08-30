namespace Labrydor.Application.Snmp;

/// <summary>Current pollable scalars for the local SNMP agent.</summary>
public interface ISnmpMetricSource
{
    Task<IReadOnlyList<SnmpMetricValue>> GetMetricsAsync(CancellationToken cancellationToken);
}
