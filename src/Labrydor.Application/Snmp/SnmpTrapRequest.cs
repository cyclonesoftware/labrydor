namespace Labrydor.Application.Snmp;

/// <summary>
/// A trap to send. Context identifiers are first-class so a receiver can tell which node, watch,
/// workflow, action, and path produced the notification without parsing a free-text message.
/// </summary>
public sealed record SnmpTrapRequest(
    string TrapOid,
    string TrapName,
    string NodeName,
    string? WatchId,
    string? WorkflowId,
    string? ActionId,
    string? Path,
    string? Error,
    string? Status,
    string? CorrelationId,
    SnmpTrapDestination? Destination = null,
    string? IdempotencyToken = null)
{
    public IReadOnlyList<SnmpVarBind> CreateVarBinds()
    {
        return new[]
        {
            StringBind(LabrydorMib.Trap.NodeName, NodeName),
            StringBind(LabrydorMib.Trap.WatchId, WatchId),
            StringBind(LabrydorMib.Trap.WorkflowId, WorkflowId),
            StringBind(LabrydorMib.Trap.ActionId, ActionId),
            StringBind(LabrydorMib.Trap.Path, Path),
            StringBind(LabrydorMib.Trap.Error, Error),
            StringBind(LabrydorMib.Trap.Status, Status),
            StringBind(LabrydorMib.Trap.CorrelationId, CorrelationId),
            StringBind(LabrydorMib.Trap.IdempotencyToken, IdempotencyToken)
        };
    }

    private static SnmpVarBind StringBind(string oid, string? value)
        => new(oid, SnmpValueType.OctetString, value ?? string.Empty);
}
