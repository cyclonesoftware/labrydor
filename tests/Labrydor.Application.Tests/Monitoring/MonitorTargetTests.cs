using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class MonitorTargetTests
{
    [Fact]
    public void ForWatchCopiesWatchDefinitionAndClassifiesPath()
    {
        Watch watch = Watch.Create(
            "incoming",
            @"\\server\share\incoming",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated, FilesystemEventKind.FileModified });

        MonitorTarget target = MonitorTarget.ForWatch(watch);

        Assert.Equal(watch.Id, target.WatchId);
        Assert.Equal(@"\\server\share\incoming", target.RootPath);
        Assert.Equal(WatchMonitoringMode.Automatic, target.RequestedMode);
        Assert.Equal(MonitorPathKind.NetworkUnc, target.PathKind);
        Assert.Equal(2, target.EventKinds.Count);
    }

    [Fact]
    public void ConstructorRejectsEmptyEventKinds()
    {
        Assert.Throws<ArgumentException>(() => new MonitorTarget(
            WatchId.New(),
            @"C:\Incoming",
            WatchMonitoringMode.Automatic,
            Array.Empty<FilesystemEventKind>()));
    }

    [Fact]
    public void ConstructorRejectsBlankRootPath()
    {
        Assert.Throws<ArgumentException>(() => new MonitorTarget(
            WatchId.New(),
            "   ",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated }));
    }
}
