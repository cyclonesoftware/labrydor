using Labrydor.Application.Retention;
using Labrydor.Application.Time;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

public sealed class RetentionHealthContributor : IHealthContributor
{
    private readonly IHistoryRetentionStore _store;
    private readonly DataRetentionOptions _options;
    private readonly IClock _clock;

    public RetentionHealthContributor(
        IHistoryRetentionStore store,
        DataRetentionOptions options,
        IClock clock)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public string Name => "retention";

    public async Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        RetentionSnapshot snapshot = await _store.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, long> metrics = new()
        {
            ["rawEvents"] = snapshot.RawEventCount,
            ["logicalEvents"] = snapshot.LogicalEventCount,
            ["workflowExecutions"] = snapshot.WorkflowExecutionCount,
            ["actionExecutions"] = snapshot.ActionExecutionCount,
            ["auditEvents"] = snapshot.AuditEventCount,
            ["databaseBytes"] = snapshot.DatabaseBytes,
            ["walBytes"] = snapshot.WalBytes,
            ["oldestRawAgeDays"] = AgeDays(snapshot.OldestRawEventUtc),
            ["oldestLogicalAgeDays"] = AgeDays(snapshot.OldestLogicalEventUtc),
            ["oldestWorkflowAgeDays"] = AgeDays(snapshot.OldestWorkflowExecutionUtc),
            ["oldestActionAgeDays"] = AgeDays(snapshot.OldestActionExecutionUtc),
            ["oldestAuditAgeDays"] = AgeDays(snapshot.OldestAuditEventUtc)
        };

        List<HealthFinding> findings = new();
        if (!_options.Enabled)
        {
            findings.Add(new HealthFinding(
                HealthFindingCodes.RetentionDisabled,
                OperationalStatus.Warning,
                "History retention is disabled; the local database can grow without bound."));
        }
        else
        {
            AddAgeFinding(findings, "raw events", snapshot.OldestRawEventUtc, _options.RawEventDays);
            AddAgeFinding(findings, "logical events", snapshot.OldestLogicalEventUtc, _options.LogicalEventDays);
            AddAgeFinding(findings, "workflow executions", snapshot.OldestWorkflowExecutionUtc, _options.WorkflowExecutionDays);
            AddAgeFinding(findings, "action executions", snapshot.OldestActionExecutionUtc, _options.ActionExecutionDays);
            AddAgeFinding(findings, "audit events", snapshot.OldestAuditEventUtc, _options.AuditDays);
            AddCapFinding(findings, "raw events", snapshot.RawEventCount, _options.RawEventMaxRows);
            AddCapFinding(findings, "logical events", snapshot.LogicalEventCount, _options.LogicalEventMaxRows);
            AddCapFinding(findings, "workflow executions", snapshot.WorkflowExecutionCount, _options.WorkflowExecutionMaxRows);
            AddCapFinding(findings, "action executions", snapshot.ActionExecutionCount, _options.ActionExecutionMaxRows);
            AddCapFinding(findings, "audit events", snapshot.AuditEventCount, _options.AuditMaxRows);
        }

        OperationalStatus status = findings.Count == 0 ? OperationalStatus.Healthy : OperationalStatus.Warning;
        string summary = findings.Count == 0
            ? $"Retention is healthy ({snapshot.DatabaseBytes} database bytes, {snapshot.WalBytes} WAL bytes)."
            : string.Join(" ", findings.Select(finding => finding.Message));
        return new HealthComponentSnapshot(Name, status, summary, findings, metrics);
    }

    private long AgeDays(DateTimeOffset? timestamp)
        => timestamp is null ? 0 : Math.Max(0, (long)(_clock.UtcNow - timestamp.Value).TotalDays);

    private void AddAgeFinding(
        ICollection<HealthFinding> findings,
        string table,
        DateTimeOffset? oldest,
        int retentionDays)
    {
        if (oldest is not null && _clock.UtcNow - oldest.Value > TimeSpan.FromDays(retentionDays + 1))
        {
            findings.Add(new HealthFinding(
                HealthFindingCodes.RetentionOverdue,
                OperationalStatus.Warning,
                $"Oldest terminal {table} data exceeds its {retentionDays}-day retention policy."));
        }
    }

    private static void AddCapFinding(
        ICollection<HealthFinding> findings,
        string table,
        long count,
        int maximum)
    {
        if (maximum > 0 && count > maximum)
        {
            findings.Add(new HealthFinding(
                HealthFindingCodes.RetentionRowCapExceeded,
                OperationalStatus.Warning,
                $"{table} count {count} exceeds its configured cap {maximum}. In-flight references may be delaying pruning."));
        }
    }
}
