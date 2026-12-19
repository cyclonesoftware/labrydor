using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A provider-neutral description of what a monitoring provider is being asked to watch.
/// This is the input to provider selection and to <see cref="IFilesystemMonitor.StartAsync"/>.
/// </summary>
public sealed record MonitorTarget
{
    public MonitorTarget(
        WatchId watchId,
        string rootPath,
        WatchMonitoringMode requestedMode,
        IReadOnlyCollection<FilesystemEventKind> eventKinds)
    {
        ArgumentNullException.ThrowIfNull(eventKinds);

        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("Monitor root path must not be blank.", nameof(rootPath));
        }

        if (eventKinds.Count == 0)
        {
            throw new ArgumentException("A monitor target must include at least one filesystem event kind.", nameof(eventKinds));
        }

        WatchId = watchId;
        RootPath = rootPath.Trim();
        RequestedMode = requestedMode;
        PathKind = MonitorPathClassifier.Classify(RootPath);
        EventKinds = eventKinds.Distinct().ToArray();
    }

    public WatchId WatchId { get; }

    public string RootPath { get; }

    public WatchMonitoringMode RequestedMode { get; }

    public MonitorPathKind PathKind { get; }

    public IReadOnlyCollection<FilesystemEventKind> EventKinds { get; }

    public static MonitorTarget ForWatch(Watch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);

        return new MonitorTarget(
            watch.Id,
            watch.RootPath,
            watch.MonitoringMode,
            watch.EventKinds);
    }

    public static MonitorTarget ForDefinition(WatchDefinition watch)
    {
        ArgumentNullException.ThrowIfNull(watch);

        return new MonitorTarget(
            watch.Id,
            watch.RootPath,
            watch.MonitoringMode,
            watch.EventKinds);
    }
}
