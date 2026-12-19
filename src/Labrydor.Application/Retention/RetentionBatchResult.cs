namespace Labrydor.Application.Retention;

public sealed record RetentionBatchResult(
    int RawEventsDeleted,
    int LogicalEventsDeleted,
    int WorkflowExecutionsDeleted,
    int ActionExecutionsDeleted,
    int AuditEventsDeleted)
{
    public int TotalDeleted => RawEventsDeleted
        + LogicalEventsDeleted
        + WorkflowExecutionsDeleted
        + ActionExecutionsDeleted
        + AuditEventsDeleted;

    public bool ReachedBatchLimit(int batchSize)
        => RawEventsDeleted >= batchSize
            || LogicalEventsDeleted >= batchSize
            || WorkflowExecutionsDeleted >= batchSize
            || ActionExecutionsDeleted >= batchSize
            || AuditEventsDeleted >= batchSize;

    public static RetentionBatchResult operator +(RetentionBatchResult left, RetentionBatchResult right)
        => new(
            left.RawEventsDeleted + right.RawEventsDeleted,
            left.LogicalEventsDeleted + right.LogicalEventsDeleted,
            left.WorkflowExecutionsDeleted + right.WorkflowExecutionsDeleted,
            left.ActionExecutionsDeleted + right.ActionExecutionsDeleted,
            left.AuditEventsDeleted + right.AuditEventsDeleted);
}
