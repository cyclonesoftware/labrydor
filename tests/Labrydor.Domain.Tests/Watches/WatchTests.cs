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

    [Fact]
    public void MarkReconciledReturnsWatchToHealthyOnlyFromReconciling()
    {
        Watch watch = CreateWatch();
        watch.EnterReconciliation();

        watch.MarkReconciled();

        Assert.Equal(WatchState.Healthy, watch.State);
    }

    [Fact]
    public void MarkReconciledRejectsTransitionWhenNotReconciling()
    {
        Watch watch = CreateWatch();

        // A watch that never entered reconciliation cannot be declared healthy: continuity loss must
        // be reconciled first.
        Assert.Throws<DomainValidationException>(() => watch.MarkReconciled());
    }

    [Fact]
    public void MarkReconciliationFailedMovesReconcilingWatchToFailed()
    {
        Watch watch = CreateWatch();
        watch.EnterReconciliation();

        watch.MarkReconciliationFailed();

        Assert.Equal(WatchState.Failed, watch.State);
    }

    [Fact]
    public void MarkReconciliationFailedRejectsTransitionWhenNotReconciling()
    {
        Watch watch = CreateWatch();

        Assert.Throws<DomainValidationException>(() => watch.MarkReconciliationFailed());
    }

    private static Watch CreateWatch()
        => Watch.Create(
            "Incoming",
            @"C:\Incoming",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated });
}
