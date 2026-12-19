using Labrydor.Application.Health;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Snmp;

/// <summary>
/// Builds trap payloads that always identify the local node and, when relevant, the watch, workflow,
/// action, path, and error. The factory is pure so payload shape can be tested without a network.
/// </summary>
public static class LabrydorTrapFactory
{
    public static SnmpTrapRequest HealthChanged(
        string nodeName,
        OperationalStatus? previousStatus,
        HealthSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);

        string error = current.Status == OperationalStatus.Healthy
            ? string.Empty
            : string.Join(" ", current.Components
                .SelectMany(component => component.Findings)
                .Select(finding => finding.Message));

        return new SnmpTrapRequest(
            LabrydorMib.Trap.HealthChanged,
            nameof(LabrydorMib.Trap.HealthChanged),
            nodeName,
            WatchId: FirstTarget(current, HealthFindingCodes.ReconciliationFailed, HealthFindingCodes.ReconciliationPending),
            WorkflowId: null,
            ActionId: null,
            Path: null,
            Error: error,
            Status: current.Status.ToString(),
            CorrelationId: previousStatus?.ToString());
    }

    public static SnmpTrapRequest QueuePressure(string nodeName, HealthSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);

        HealthComponentSnapshot? queue = current.Components.FirstOrDefault(component =>
            string.Equals(component.Name, HealthSnapshotProvider.QueueComponentName, StringComparison.Ordinal));

        string error = queue is null
            ? $"Queue pressure is {current.QueuePressure}."
            : string.Join(" ", queue.Findings.Select(finding => finding.Message));

        return new SnmpTrapRequest(
            LabrydorMib.Trap.QueuePressure,
            nameof(LabrydorMib.Trap.QueuePressure),
            nodeName,
            WatchId: null,
            WorkflowId: null,
            ActionId: null,
            Path: null,
            Error: error,
            Status: current.QueuePressure.ToString(),
            CorrelationId: null);
    }

    public static SnmpTrapRequest WatchUnhealthy(string nodeName, HealthFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        return new SnmpTrapRequest(
            LabrydorMib.Trap.WatchUnhealthy,
            nameof(LabrydorMib.Trap.WatchUnhealthy),
            nodeName,
            WatchId: finding.Target,
            WorkflowId: null,
            ActionId: null,
            Path: null,
            Error: finding.Message,
            Status: finding.Status.ToString(),
            CorrelationId: finding.Code);
    }

    public static SnmpTrapRequest WorkflowFailed(
        string nodeName,
        string watchId,
        string workflowId,
        string? actionId,
        string path,
        string? error,
        string? correlationId)
    {
        return new SnmpTrapRequest(
            LabrydorMib.Trap.WorkflowFailed,
            nameof(LabrydorMib.Trap.WorkflowFailed),
            nodeName,
            watchId,
            workflowId,
            actionId,
            path,
            error,
            Status: "Failed",
            correlationId);
    }

    public static SnmpTrapRequest ActionFailed(
        string nodeName,
        WorkflowActionContext context,
        string? error)
    {
        ArgumentNullException.ThrowIfNull(context);

        return new SnmpTrapRequest(
            LabrydorMib.Trap.ActionFailed,
            nameof(LabrydorMib.Trap.ActionFailed),
            nodeName,
            context.WatchId.ToString(),
            context.WorkflowId.ToString(),
            context.Action.Id.ToString(),
            context.TriggerEvent.Path,
            error,
            Status: "Failed",
            context.TriggerEvent.CorrelationId,
            IdempotencyToken: context.AttemptToken);
    }

    public static SnmpTrapRequest ActionTrap(
        string nodeName,
        WorkflowActionContext context,
        string? error,
        string? trapOid)
    {
        ArgumentNullException.ThrowIfNull(context);

        string oid = string.IsNullOrWhiteSpace(trapOid) ? LabrydorMib.Trap.ActionFailed : trapOid.Trim();

        return new SnmpTrapRequest(
            oid,
            "SendSnmpTrap",
            nodeName,
            context.WatchId.ToString(),
            context.WorkflowId.ToString(),
            context.Action.Id.ToString(),
            context.TriggerEvent.Path,
            error,
            Status: context.TriggerEvent.Kind.ToString(),
            context.TriggerEvent.CorrelationId,
            IdempotencyToken: context.AttemptToken);
    }

    private static string? FirstTarget(HealthSnapshot snapshot, params string[] codes)
    {
        return snapshot.Components
            .SelectMany(component => component.Findings)
            .FirstOrDefault(finding => codes.Contains(finding.Code, StringComparer.Ordinal))
            ?.Target;
    }
}
