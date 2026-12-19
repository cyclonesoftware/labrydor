using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Writes a structured log entry describing the triggering event. This is a safe, side-effect-light action
/// with no external dependency, useful as a workflow step for observability or as a placeholder terminal
/// action. It always succeeds unless the message is missing.
/// </summary>
public sealed class WriteStructuredLogActionExecutor : IWorkflowActionExecutor
{
    private readonly IStructuredLogSink _sink;

    public WriteStructuredLogActionExecutor(IStructuredLogSink sink)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
    }

    public WorkflowActionKind Kind => WorkflowActionKind.WriteStructuredLog;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        string? message = NetworkActionParameters.Get(context.Action, NetworkActionParameters.Message);
        if (string.IsNullOrWhiteSpace(message))
        {
            return Task.FromResult(WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidParameters, "A 'message' parameter is required."));
        }

        StructuredLogLevel level = NetworkActionParameters.Get(context.Action, NetworkActionParameters.Level)?.ToLowerInvariant() switch
        {
            "warning" => StructuredLogLevel.Warning,
            "error" => StructuredLogLevel.Error,
            _ => StructuredLogLevel.Information
        };

        Dictionary<string, string> properties = new(StringComparer.Ordinal)
        {
            ["watchId"] = context.WatchId.ToString(),
            ["workflowId"] = context.WorkflowId.ToString(),
            ["executionId"] = context.ExecutionId.ToString(),
            ["actionId"] = context.Action.Id.ToString(),
            ["logicalEventId"] = context.TriggerEvent.Id.ToString(),
            ["correlationId"] = context.TriggerEvent.CorrelationId ?? string.Empty,
            ["attemptToken"] = context.AttemptToken,
            ["attempt"] = context.Attempt.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["eventKind"] = context.TriggerEvent.Kind.ToString(),
            ["path"] = context.TriggerEvent.Path
        };

        _sink.Write(new StructuredLogEntry(level, message, properties));

        return Task.FromResult(WorkflowActionResult.Succeeded(NetworkActionResultCodes.LogWritten, "Structured log entry written."));
    }
}
