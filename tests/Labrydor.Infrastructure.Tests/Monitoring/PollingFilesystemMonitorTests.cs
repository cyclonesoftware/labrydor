using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Monitoring;

public sealed class PollingFilesystemMonitorTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly string _databasePath;
    private readonly MutableTestClock _clock = new(new DateTimeOffset(2026, 8, 27, 12, 0, 0, TimeSpan.Zero));

    public PollingFilesystemMonitorTests()
    {
        string baseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _rootDirectory = Path.Combine(baseDirectory, "watch");
        Directory.CreateDirectory(_rootDirectory);
        _databasePath = Path.Combine(baseDirectory, "agent.db");

        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        migrator.MigrateAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    [Fact]
    public void PollingMonitorAdvertisesPollingModeAndAcceptsAnyPathKind()
    {
        PollingFilesystemMonitor monitor = CreateMonitor();

        Assert.Equal(WatchMonitoringMode.Polling, monitor.Mode);
        Assert.Equal("Polling", monitor.Name);
        Assert.True(monitor.CanMonitor(Target(_rootDirectory)));
        Assert.True(monitor.CanMonitor(Target(@"\\server\share")));
    }

    [Fact]
    public async Task StartThrowsWhenCancellationAlreadyRequested()
    {
        PollingFilesystemMonitor monitor = CreateMonitor();
        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            monitor.StartAsync(Target(_rootDirectory), new RecordingRawFilesystemEventSink(), cts.Token));
    }

    [Fact]
    public async Task SessionMovesThroughLifecycleAndReportsPollingHealth()
    {
        // A long interval keeps the background loop idle after its initial cycle so the test
        // asserts lifecycle transitions deterministically.
        PollingFilesystemMonitor monitor = CreateMonitor(new PollingMonitorOptions { Interval = TimeSpan.FromHours(1) });

        await using IFilesystemMonitorSession session =
            await monitor.StartAsync(Target(_rootDirectory), new RecordingRawFilesystemEventSink(), CancellationToken.None);

        Assert.Equal(MonitorSessionState.Running, session.State);
        Assert.Equal("Polling", session.GetHealthSnapshot().Provider);

        await session.PauseAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Paused, session.State);

        await session.ResumeAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Running, session.State);

        await session.StopAsync(CancellationToken.None);
        Assert.Equal(MonitorSessionState.Stopped, session.State);
    }

    private PollingFilesystemMonitor CreateMonitor(PollingMonitorOptions? options = null)
        => new(
            new SqlitePollingSnapshotStore(_databasePath),
            options ?? new PollingMonitorOptions { Interval = TimeSpan.FromHours(1) },
            _clock);

    private static MonitorTarget Target(string rootPath)
        => new(
            WatchId.New(),
            rootPath,
            WatchMonitoringMode.Polling,
            new[] { FilesystemEventKind.FileCreated });

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? baseDirectory = Path.GetDirectoryName(_rootDirectory);

        if (!string.IsNullOrWhiteSpace(baseDirectory) && Directory.Exists(baseDirectory))
        {
            Directory.Delete(baseDirectory, recursive: true);
        }
    }
}
