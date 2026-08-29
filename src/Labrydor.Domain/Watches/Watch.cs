using Labrydor.Domain.Common;

namespace Labrydor.Domain.Watches;

public sealed class Watch
{
    private readonly List<FilesystemEventKind> _eventKinds;

    private Watch(
        WatchId id,
        string name,
        string rootPath,
        WatchMonitoringMode monitoringMode,
        IEnumerable<FilesystemEventKind> eventKinds)
    {
        Id = id;
        Name = Guard.NotBlank(name, nameof(name));
        RootPath = Guard.NotBlank(rootPath, nameof(rootPath));
        MonitoringMode = monitoringMode;
        State = WatchState.Unknown;
        _eventKinds = eventKinds.Distinct().ToList();

        if (_eventKinds.Count == 0)
        {
            throw new DomainValidationException("A watch must include at least one filesystem event kind.");
        }
    }

    public WatchId Id { get; }

    public string Name { get; }

    public string RootPath { get; }

    public WatchMonitoringMode MonitoringMode { get; }

    public WatchState State { get; private set; }

    public IReadOnlyCollection<FilesystemEventKind> EventKinds => _eventKinds;

    public static Watch Create(
        string name,
        string rootPath,
        WatchMonitoringMode monitoringMode,
        IEnumerable<FilesystemEventKind> eventKinds)
        => new(WatchId.New(), name, rootPath, monitoringMode, eventKinds);

    public void EnterReconciliation()
    {
        State = WatchState.Reconciling;
    }

    /// <summary>
    /// Marks the watch healthy after reconciliation has completed. A watch can only become healthy
    /// out of reconciliation, so continuity loss cannot be cleared without reconciling first.
    /// </summary>
    public void MarkReconciled()
    {
        if (State != WatchState.Reconciling)
        {
            throw new DomainValidationException(
                $"A watch can only be marked reconciled from the {nameof(WatchState.Reconciling)} state, but it is {State}.");
        }

        State = WatchState.Healthy;
    }

    /// <summary>
    /// Records that reconciliation could not complete. The watch stays unhealthy (failed) rather than
    /// resuming normal processing against an unverified filesystem state.
    /// </summary>
    public void MarkReconciliationFailed()
    {
        if (State != WatchState.Reconciling)
        {
            throw new DomainValidationException(
                $"A watch can only fail reconciliation from the {nameof(WatchState.Reconciling)} state, but it is {State}.");
        }

        State = WatchState.Failed;
    }
}
