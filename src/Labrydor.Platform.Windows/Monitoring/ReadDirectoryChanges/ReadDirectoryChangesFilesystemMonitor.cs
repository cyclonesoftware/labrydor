using Labrydor.Application.Monitoring;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed class ReadDirectoryChangesFilesystemMonitor : IFilesystemMonitor
{
    private readonly IReadDirectoryChangesReaderFactory _readerFactory;
    private readonly ReadDirectoryChangesMonitorOptions _options;
    private readonly IClock _clock;

    public ReadDirectoryChangesFilesystemMonitor(IClock clock)
        : this(new WindowsReadDirectoryChangesReaderFactory(), new ReadDirectoryChangesMonitorOptions(), clock)
    {
    }

    public ReadDirectoryChangesFilesystemMonitor(
        IReadDirectoryChangesReaderFactory readerFactory,
        ReadDirectoryChangesMonitorOptions options,
        IClock clock)
    {
        _readerFactory = readerFactory ?? throw new ArgumentNullException(nameof(readerFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options.Validate();
    }

    public string Name => ReadDirectoryChangesScanCycle.ProviderName;

    public WatchMonitoringMode Mode => WatchMonitoringMode.ReadDirectoryChanges;

    public bool CanMonitor(MonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return OperatingSystem.IsWindows() &&
            (target.PathKind == MonitorPathKind.Local || target.PathKind == MonitorPathKind.NetworkUnc);
    }

    public Task<IFilesystemMonitorSession> StartAsync(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(sink);
        cancellationToken.ThrowIfCancellationRequested();

        if (!CanMonitor(target))
        {
            throw new ReadDirectoryChangesUnavailableException(
                $"ReadDirectoryChangesW monitoring is not available for '{target.RootPath}'.");
        }

        ReadDirectoryChangesScanCycle cycle = new(target, sink, _readerFactory, _options, _clock);
        ReadDirectoryChangesFilesystemMonitorSession session = new(
            cycle,
            target.WatchId,
            cancellationToken);
        session.StartLoop();

        return Task.FromResult<IFilesystemMonitorSession>(session);
    }
}
