using Labrydor.Domain.Common;
using Labrydor.Domain.Watches;

namespace Labrydor.Domain.Tests.Watches;

public sealed class WatchTests
{
    [Fact]
    public void CreateRequiresAtLeastOneEventKind()
    {
        Assert.Throws<DomainValidationException>(() =>
            Watch.Create(
                "Incoming",
                @"C:\Incoming",
                WatchMonitoringMode.Automatic,
                Array.Empty<FilesystemEventKind>()));
    }

    [Fact]
    public void EnterReconciliationMarksWatchReconciling()
    {
        Watch watch = Watch.Create(
            "Incoming",
            @"C:\Incoming",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated, FilesystemEventKind.FileCreated });

        watch.EnterReconciliation();

        Assert.Equal(WatchState.Reconciling, watch.State);
        Assert.Single(watch.EventKinds);
    }
}
