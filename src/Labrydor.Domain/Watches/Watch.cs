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
}
