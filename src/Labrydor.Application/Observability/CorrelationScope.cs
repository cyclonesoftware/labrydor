using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;

namespace Labrydor.Application.Observability;

/// <summary>
/// Builds logger scopes so every log line in a processing step carries the identifiers an admin needs
/// to join raw event, logical event, workflow, and action history.
/// </summary>
public static class CorrelationScope
{
    public static Dictionary<string, object> ForRawEvent(DurableFilesystemEvent filesystemEvent)
    {
        ArgumentNullException.ThrowIfNull(filesystemEvent);

        return new Dictionary<string, object>(3)
        {
            [CorrelationProperties.RawEventId] = filesystemEvent.Id.ToString(),
            [CorrelationProperties.WatchId] = filesystemEvent.WatchId.ToString(),
            [CorrelationProperties.Path] = filesystemEvent.Path
        };
    }

    public static Dictionary<string, object> ForLogicalEvent(LogicalFilesystemEvent logicalEvent)
    {
        ArgumentNullException.ThrowIfNull(logicalEvent);

        Dictionary<string, object> properties = new(5)
        {
            [CorrelationProperties.LogicalEventId] = logicalEvent.Id.ToString(),
            [CorrelationProperties.WatchId] = logicalEvent.WatchId.ToString(),
            [CorrelationProperties.Path] = logicalEvent.Path
        };

        if (logicalEvent.RawEventId is { } rawEventId)
        {
            properties[CorrelationProperties.RawEventId] = rawEventId.ToString();
        }

        if (!string.IsNullOrWhiteSpace(logicalEvent.CorrelationId))
        {
            properties[CorrelationProperties.CorrelationId] = logicalEvent.CorrelationId;
        }

        return properties;
    }

    public static Dictionary<string, object> ForWorkflow(
        WorkflowExecutionState execution,
        LogicalFilesystemEvent? trigger)
    {
        ArgumentNullException.ThrowIfNull(execution);

        Dictionary<string, object> properties = new(6)
        {
            [CorrelationProperties.WorkflowExecutionId] = execution.Id.ToString(),
            [CorrelationProperties.WorkflowId] = execution.WorkflowId.ToString(),
            [CorrelationProperties.WatchId] = execution.WatchId.ToString(),
            [CorrelationProperties.LogicalEventId] = execution.LogicalEventId.ToString()
        };

        if (trigger is not null)
        {
            if (!string.IsNullOrWhiteSpace(trigger.CorrelationId))
            {
                properties[CorrelationProperties.CorrelationId] = trigger.CorrelationId;
            }

            properties[CorrelationProperties.Path] = trigger.Path;
        }

        return properties;
    }

    public static Dictionary<string, object> ForAction(WorkflowActionContext context, ActionExecutionId? actionExecutionId = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        Dictionary<string, object> properties = new(8)
        {
            [CorrelationProperties.WorkflowExecutionId] = context.ExecutionId.ToString(),
            [CorrelationProperties.WorkflowId] = context.WorkflowId.ToString(),
            [CorrelationProperties.WatchId] = context.WatchId.ToString(),
            [CorrelationProperties.ActionId] = context.Action.Id.ToString(),
            [CorrelationProperties.LogicalEventId] = context.TriggerEvent.Id.ToString(),
            [CorrelationProperties.Path] = context.TriggerEvent.Path
        };

        if (actionExecutionId is { } id)
        {
            properties[CorrelationProperties.ActionExecutionId] = id.ToString();
        }

        if (!string.IsNullOrWhiteSpace(context.TriggerEvent.CorrelationId))
        {
            properties[CorrelationProperties.CorrelationId] = context.TriggerEvent.CorrelationId;
        }

        return properties;
    }
}
