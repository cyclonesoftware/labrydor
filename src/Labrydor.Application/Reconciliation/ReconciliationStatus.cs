namespace Labrydor.Application.Reconciliation;

/// <summary>
/// The reconciliation state of a single watch. A watch that has lost monitoring continuity
/// cannot be considered healthy until reconciliation has compared actual filesystem state and
/// completed. The status is persisted so the requirement survives an Agent restart.
/// </summary>
public enum ReconciliationStatus
{
    /// <summary>No reconciliation is currently required for the watch.</summary>
    NotRequired = 0,

    /// <summary>A continuity gap was detected; reconciliation is required but has not started.</summary>
    Pending = 1,

    /// <summary>Reconciliation is actively scanning and comparing filesystem state.</summary>
    InProgress = 2,

    /// <summary>Reconciliation completed and normal processing may resume for the watch.</summary>
    Completed = 3,

    /// <summary>Reconciliation could not complete (for example the watch root was unavailable);
    /// the watch must not be treated as healthy and the reason is retained for diagnostics.</summary>
    Failed = 4
}
