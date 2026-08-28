using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// Default provider selection.
///
/// An explicitly requested mode must be served by a provider of that exact mode that also
/// accepts the target; otherwise selection fails rather than silently downgrading.
///
/// <see cref="WatchMonitoringMode.Automatic"/> resolves against a preference list chosen by
/// path kind: local paths prefer the USN Change Journal, then ReadDirectoryChangesW, then
/// polling; network (UNC) paths skip USN — which is a local-volume facility — and prefer
/// ReadDirectoryChangesW, then polling. The first preferred mode with an available,
/// accepting provider wins.
/// </summary>
public sealed class FilesystemMonitorSelector : IFilesystemMonitorSelector
{
    private static readonly WatchMonitoringMode[] LocalAutomaticPreference =
    {
        WatchMonitoringMode.UsnJournal,
        WatchMonitoringMode.ReadDirectoryChanges,
        WatchMonitoringMode.Polling
    };

    private static readonly WatchMonitoringMode[] NetworkAutomaticPreference =
    {
        WatchMonitoringMode.ReadDirectoryChanges,
        WatchMonitoringMode.Polling
    };

    private readonly IReadOnlyList<IFilesystemMonitor> _monitors;

    public FilesystemMonitorSelector(IEnumerable<IFilesystemMonitor> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        _monitors = monitors.ToArray();
    }

    public IFilesystemMonitor Select(MonitorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (target.RequestedMode != WatchMonitoringMode.Automatic)
        {
            IFilesystemMonitor? explicitMonitor = FindMonitor(target.RequestedMode, target);

            if (explicitMonitor is not null)
            {
                return explicitMonitor;
            }

            throw new MonitorProviderNotFoundException(
                target,
                $"No monitoring provider for mode '{target.RequestedMode}' can monitor path kind '{target.PathKind}'.");
        }

        WatchMonitoringMode[] preference = target.PathKind == MonitorPathKind.NetworkUnc
            ? NetworkAutomaticPreference
            : LocalAutomaticPreference;

        foreach (WatchMonitoringMode mode in preference)
        {
            IFilesystemMonitor? candidate = FindMonitor(mode, target);

            if (candidate is not null)
            {
                return candidate;
            }
        }

        throw new MonitorProviderNotFoundException(
            target,
            $"No monitoring provider is available for automatic selection on path kind '{target.PathKind}'.");
    }

    private IFilesystemMonitor? FindMonitor(WatchMonitoringMode mode, MonitorTarget target)
    {
        foreach (IFilesystemMonitor monitor in _monitors)
        {
            if (monitor.Mode == mode && monitor.CanMonitor(target))
            {
                return monitor;
            }
        }

        return null;
    }
}
