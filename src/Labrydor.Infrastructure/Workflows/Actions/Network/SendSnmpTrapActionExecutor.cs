using Labrydor.Application.Snmp;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Sends an SNMP trap describing the triggering event. The payload always identifies node, watch,
/// workflow, action, path, and error. Credentials come from secret references and are never logged.
/// </summary>
public sealed class SendSnmpTrapActionExecutor : IWorkflowActionExecutor
{
    private readonly ISnmpTrapSender _trapSender;

    public SendSnmpTrapActionExecutor(ISnmpTrapSender trapSender)
    {
        _trapSender = trapSender ?? throw new ArgumentNullException(nameof(trapSender));
    }

    public WorkflowActionKind Kind => WorkflowActionKind.SendSnmpTrap;

    public async Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        string? host = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpHost);
        if (string.IsNullOrWhiteSpace(host))
        {
            return WorkflowActionResult.Permanent(
                NetworkActionResultCodes.TrapTargetMissing,
                "A 'host' parameter is required for SendSnmpTrap.");
        }

        int port = NetworkActionParameters.GetInt(context.Action, NetworkActionParameters.SnmpPort, 162);
        SnmpVersionKind version = ParseVersion(NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpVersion));
        string? error = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpError)
            ?? NetworkActionParameters.Get(context.Action, NetworkActionParameters.Message);
        string? trapOid = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpTrapOid);

        SnmpTrapDestination destination = new(
            host,
            port,
            version,
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpCommunitySecret),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpUser),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpAuthSecret),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpPrivSecret),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpAuthProtocol),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SnmpPrivProtocol));

        SnmpTrapRequest request = LabrydorTrapFactory.ActionTrap(Environment.MachineName, context, error, trapOid)
            with { Destination = destination };

        try
        {
            await _trapSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return WorkflowActionResult.Retryable(
                NetworkActionResultCodes.TrapSendFailed,
                $"SNMP trap could not be sent: {exception.Message}");
        }

        return WorkflowActionResult.Succeeded(NetworkActionResultCodes.TrapSent, "SNMP trap sent.");
    }

    private static SnmpVersionKind ParseVersion(string? value)
        => string.Equals(value, "v3", StringComparison.OrdinalIgnoreCase)
            ? SnmpVersionKind.V3
            : SnmpVersionKind.V2c;
}
