using Labrydor.Application.Events;
using Labrydor.Application.Persistence;
using Labrydor.Application.Workflows;

namespace Labrydor.Application.LocalControl;

/// <summary>Read-only local history queries: recent workflow executions, event queue summary, and audit log.</summary>
public sealed class LocalHistoryService
{
    private readonly IWorkflowExecutionStore _workflowStore;
    private readonly IFilesystemEventStore _eventStore;
    private readonly IAuditEventStore _auditStore;

    public LocalHistoryService(
        IWorkflowExecutionStore workflowStore,
        IFilesystemEventStore eventStore,
        IAuditEventStore auditStore)
    {
        _workflowStore = workflowStore ?? throw new ArgumentNullException(nameof(workflowStore));
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _auditStore = auditStore ?? throw new ArgumentNullException(nameof(auditStore));
    }

    public Task<IReadOnlyList<WorkflowExecutionState>> GetRecentWorkflowsAsync(int limit, CancellationToken cancellationToken)
        => _workflowStore.GetRecentWorkflowExecutionsAsync(Clamp(limit), cancellationToken);

    public Task<FilesystemEventStoreSummary> GetEventSummaryAsync(CancellationToken cancellationToken)
        => _eventStore.GetSummaryAsync(cancellationToken);

    public Task<IReadOnlyList<AuditEvent>> GetRecentAuditAsync(int limit, CancellationToken cancellationToken)
        => _auditStore.GetRecentAsync(Clamp(limit), cancellationToken);

    private static int Clamp(int limit) => limit switch
    {
        < 1 => 50,
        > 500 => 500,
        _ => limit
    };
}
