namespace Labrydor.Application.Retention;

public sealed class DataRetentionOptions
{
    public const int DefaultAuditDays = 365;

    public bool Enabled { get; set; } = true;

    public int InitialDelayMinutes { get; set; } = 10;

    public int IntervalHours { get; set; } = 6;

    public int BatchSize { get; set; } = 500;

    public int MaxBatchesPerRun { get; set; } = 20;

    public int BatchDelayMilliseconds { get; set; } = 25;

    public int RawEventDays { get; set; } = 30;

    public int RawEventMaxRows { get; set; } = 1_000_000;

    public int LogicalEventDays { get; set; } = 30;

    public int LogicalEventMaxRows { get; set; } = 500_000;

    public int WorkflowExecutionDays { get; set; } = 30;

    public int WorkflowExecutionMaxRows { get; set; } = 250_000;

    public int ActionExecutionDays { get; set; } = 30;

    public int ActionExecutionMaxRows { get; set; } = 1_000_000;

    public int AuditDays { get; set; } = DefaultAuditDays;

    public int AuditMaxRows { get; set; } = 500_000;

    public int IncrementalVacuumPages { get; set; } = 2_000;

    public void Validate()
    {
        ValidatePositive(InitialDelayMinutes, nameof(InitialDelayMinutes));
        ValidatePositive(IntervalHours, nameof(IntervalHours));
        ValidatePositive(BatchSize, nameof(BatchSize));
        ValidatePositive(MaxBatchesPerRun, nameof(MaxBatchesPerRun));
        ValidateNonNegative(BatchDelayMilliseconds, nameof(BatchDelayMilliseconds));
        ValidatePositive(RawEventDays, nameof(RawEventDays));
        ValidateNonNegative(RawEventMaxRows, nameof(RawEventMaxRows));
        ValidatePositive(LogicalEventDays, nameof(LogicalEventDays));
        ValidateNonNegative(LogicalEventMaxRows, nameof(LogicalEventMaxRows));
        ValidatePositive(WorkflowExecutionDays, nameof(WorkflowExecutionDays));
        ValidateNonNegative(WorkflowExecutionMaxRows, nameof(WorkflowExecutionMaxRows));
        ValidatePositive(ActionExecutionDays, nameof(ActionExecutionDays));
        ValidateNonNegative(ActionExecutionMaxRows, nameof(ActionExecutionMaxRows));
        ValidatePositive(AuditDays, nameof(AuditDays));
        ValidateNonNegative(AuditMaxRows, nameof(AuditMaxRows));
        ValidateNonNegative(IncrementalVacuumPages, nameof(IncrementalVacuumPages));
    }

    private static void ValidatePositive(int value, string name)
    {
        if (value <= 0)
        {
            throw new InvalidOperationException($"Retention:{name} must be greater than zero.");
        }
    }

    private static void ValidateNonNegative(int value, string name)
    {
        if (value < 0)
        {
            throw new InvalidOperationException($"Retention:{name} must not be negative.");
        }
    }
}
