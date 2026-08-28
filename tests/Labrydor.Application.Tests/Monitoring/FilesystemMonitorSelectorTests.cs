using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class FilesystemMonitorSelectorTests
{
    [Fact]
    public void SelectHonorsExplicitlyRequestedMode()
    {
        FakeFilesystemMonitor usn = new(WatchMonitoringMode.UsnJournal);
        FakeFilesystemMonitor polling = new(WatchMonitoringMode.Polling);
        FilesystemMonitorSelector selector = new(new IFilesystemMonitor[] { usn, polling });

        IFilesystemMonitor selected = selector.Select(
            CreateTarget(@"C:\Incoming", WatchMonitoringMode.Polling));

        Assert.Same(polling, selected);
    }

    [Fact]
    public void SelectFailsWhenRequestedModeCannotServeTarget()
    {
        // USN provider that rejects UNC paths, and no other provider registered.
        FakeFilesystemMonitor usn = new(
            WatchMonitoringMode.UsnJournal,
            canMonitor: target => target.PathKind == MonitorPathKind.Local);
        FilesystemMonitorSelector selector = new(new IFilesystemMonitor[] { usn });

        MonitorTarget target = CreateTarget(@"\\server\share", WatchMonitoringMode.UsnJournal);

        MonitorProviderNotFoundException exception =
            Assert.Throws<MonitorProviderNotFoundException>(() => selector.Select(target));
        Assert.Equal(WatchMonitoringMode.UsnJournal, exception.RequestedMode);
        Assert.Equal(MonitorPathKind.NetworkUnc, exception.PathKind);
    }

    [Fact]
    public void AutomaticSelectionPrefersUsnForLocalPaths()
    {
        FakeFilesystemMonitor usn = new(WatchMonitoringMode.UsnJournal);
        FakeFilesystemMonitor rdcw = new(WatchMonitoringMode.ReadDirectoryChanges);
        FakeFilesystemMonitor polling = new(WatchMonitoringMode.Polling);
        FilesystemMonitorSelector selector = new(new IFilesystemMonitor[] { polling, rdcw, usn });

        IFilesystemMonitor selected = selector.Select(
            CreateTarget(@"C:\Incoming", WatchMonitoringMode.Automatic));

        Assert.Same(usn, selected);
    }

    [Fact]
    public void AutomaticSelectionSkipsUsnForNetworkPaths()
    {
        // USN accepts nothing on UNC; ReadDirectoryChanges is next in the network preference.
        FakeFilesystemMonitor usn = new(
            WatchMonitoringMode.UsnJournal,
            canMonitor: target => target.PathKind == MonitorPathKind.Local);
        FakeFilesystemMonitor rdcw = new(WatchMonitoringMode.ReadDirectoryChanges);
        FakeFilesystemMonitor polling = new(WatchMonitoringMode.Polling);
        FilesystemMonitorSelector selector = new(new IFilesystemMonitor[] { usn, rdcw, polling });

        IFilesystemMonitor selected = selector.Select(
            CreateTarget(@"\\server\share", WatchMonitoringMode.Automatic));

        Assert.Same(rdcw, selected);
    }

    [Fact]
    public void AutomaticSelectionFallsBackToPollingWhenOnlyPollingIsAvailable()
    {
        FakeFilesystemMonitor polling = new(WatchMonitoringMode.Polling);
        FilesystemMonitorSelector selector = new(new IFilesystemMonitor[] { polling });

        IFilesystemMonitor selected = selector.Select(
            CreateTarget(@"\\server\share", WatchMonitoringMode.Automatic));

        Assert.Same(polling, selected);
    }

    [Fact]
    public void AutomaticSelectionFailsWhenNoProviderIsRegistered()
    {
        FilesystemMonitorSelector selector = new(Array.Empty<IFilesystemMonitor>());

        Assert.Throws<MonitorProviderNotFoundException>(() =>
            selector.Select(CreateTarget(@"C:\Incoming", WatchMonitoringMode.Automatic)));
    }

    private static MonitorTarget CreateTarget(string rootPath, WatchMonitoringMode mode)
        => new(
            WatchId.New(),
            rootPath,
            mode,
            new[] { FilesystemEventKind.FileCreated });
}
