using Labrydor.Application.Monitoring;
using Labrydor.Application.Persistence;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

public sealed class UsnJournalFilesystemMonitor : IFilesystemMonitor
{
    private readonly ICheckpointStore _checkpointStore;
    private readonly IUsnJournalReader _reader;
    private readonly UsnJournalMonitorOptions _options;
    private readonly IClock _clock;

    public UsnJournalFilesystemMonitor(
        ICheckpointStore checkpointStore,
        IClock clock)
        : this(checkpointStore, new WindowsUsnJournalReader(), new UsnJournalMonitorOptions(), clock)
    {
    }

    public UsnJournalFilesystemMonitor(
        ICheckpointStore checkpointStore,
        IUsnJournalReader reader,
        UsnJournalMonitorOptions options,
        IClock clock)
    {
        _checkpointStore = checkpointStore ?? throw new ArgumentNullException(nameof(checkpointStore));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options.Validate();
    }

    public string Name => UsnJournalScanCycle.ProviderName;

    public WatchMonitoringMode Mode => WatchMonitoringMode.UsnJournal;

    public bool CanMonitor(MonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return OperatingSystem.IsWindows() &&
            target.PathKind == MonitorPathKind.Local &&
            TryGetRoot(target.RootPath, out string? rootPath) &&
            IsSupportedLocalVolume(rootPath) &&
            CanOpenJournal(target.RootPath);
    }

    /// <summary>
    /// Probes the journal the way the scan cycle will use it. Reading the USN journal needs a volume handle,
    /// which a non-administrator account (such as the default virtual service account) is denied. Declining
    /// here lets automatic selection fall back to ReadDirectoryChangesW, instead of starting a session that
    /// reports Degraded on every cycle and drives a full reconciliation rescan each time.
    /// </summary>
    private bool CanOpenJournal(string rootPath)
    {
        try
        {
            // The Windows reader completes synchronously; selection is a one-off at session start.
            _reader.QueryVolumeAsync(rootPath, CancellationToken.None).AsTask().GetAwaiter().GetResult();
            return true;
        }
        catch (Exception exception) when (exception is UsnJournalException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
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
            throw new UsnJournalUnavailableException(
                $"USN Change Journal monitoring is not available for '{target.RootPath}'.");
        }

        UsnJournalScanCycle cycle = new(
            target,
            sink,
            _checkpointStore,
            _reader,
            _options,
            _clock);

        UsnJournalFilesystemMonitorSession session = new(
            cycle,
            target.WatchId,
            _options.Interval,
            cancellationToken);
        session.StartLoop();

        return Task.FromResult<IFilesystemMonitorSession>(session);
    }

    private static bool TryGetRoot(string path, out string rootPath)
    {
        rootPath = string.Empty;

        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(path));

            if (string.IsNullOrWhiteSpace(root))
            {
                return false;
            }

            rootPath = root;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool IsSupportedLocalVolume(string rootPath)
    {
        try
        {
            DriveInfo drive = new(rootPath);
            return drive.DriveType == DriveType.Fixed &&
                (string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(drive.DriveFormat, "ReFS", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
