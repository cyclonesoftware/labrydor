namespace Labrydor.Application.Observability;

/// <summary>Canonical structured-log property names for tracing a file through the Agent pipeline.</summary>
public static class CorrelationProperties
{
    public const string RawEventId = "RawEventId";
    public const string LogicalEventId = "LogicalEventId";
    public const string CorrelationId = "CorrelationId";
    public const string WatchId = "WatchId";
    public const string WorkflowId = "WorkflowId";
    public const string WorkflowExecutionId = "WorkflowExecutionId";
    public const string ActionId = "ActionId";
    public const string ActionExecutionId = "ActionExecutionId";
    public const string Path = "Path";
}
