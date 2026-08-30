using Labrydor.Application.Workflows;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Failed and retrying workflow executions are warnings, not node failure: a single bad file must not
/// mark the Agent failed while other watches still run. Counts are exposed as metrics for SNMP.
/// </summary>
public sealed class WorkflowHealthContributor : IHealthContributor
{
    public const string ComponentName = "workflows";

    private readonly IWorkflowExecutionStore _workflowStore;

    public WorkflowHealthContributor(IWorkflowExecutionStore workflowStore)
    {
        _workflowStore = workflowStore ?? throw new ArgumentNullException(nameof(workflowStore));
    }

    public string Name => ComponentName;

    public async Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        WorkflowExecutionStoreSummary summary = await _workflowStore.GetSummaryAsync(cancellationToken).ConfigureAwait(false);

        Dictionary<string, long> metrics = new(7)
        {
            ["pending"] = summary.PendingCount,
            ["running"] = summary.RunningCount,
            ["succeeded"] = summary.SucceededCount,
            ["failed"] = summary.FailedCount,
            ["waitingRetry"] = summary.WaitingForRetryCount,
            ["actionsSucceeded"] = summary.ActionSucceededCount,
            ["actionsFailed"] = summary.ActionFailedCount
        };

        List<HealthFinding> findings = new();
        OperationalStatus status = OperationalStatus.Healthy;

        if (summary.FailedCount > 0)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Warning);
            findings.Add(new HealthFinding(
                HealthFindingCodes.FailedWorkflows,
                OperationalStatus.Warning,
                $"{summary.FailedCount} workflow execution(s) have failed."));
        }

        if (summary.WaitingForRetryCount > 0)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Warning);
            findings.Add(new HealthFinding(
                HealthFindingCodes.WorkflowsWaitingRetry,
                OperationalStatus.Warning,
                $"{summary.WaitingForRetryCount} workflow execution(s) are waiting to retry."));
        }

        string summaryText = status == OperationalStatus.Healthy
            ? $"Workflows are healthy ({summary.RunningCount} running, {summary.FailedCount} failed)."
            : string.Join(" ", findings.Select(finding => finding.Message));

        return new HealthComponentSnapshot(ComponentName, status, summaryText, findings, metrics);
    }
}
