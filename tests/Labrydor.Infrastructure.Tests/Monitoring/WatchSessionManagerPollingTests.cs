using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Monitoring;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Time;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Monitoring;

public sealed class WatchSessionManagerPollingTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly string _databasePath;

    public WatchSessionManagerPollingTests()
    {
        string baseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _rootDirectory = Path.Combine(baseDirectory, "watch");
        Directory.CreateDirectory(_rootDirectory);
        _databasePath = Path.Combine(baseDirectory, "agent.db");
    }

    [Fact]
    public async Task PollingSessionEnqueuesAFileCreatedUnderTheWatchRoot()
    {
        await using WatchHarness harness = await WatchHarness.CreateAsync(_rootDirectory, _databasePath);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);
        await harness.WaitForFirstScanAsync();

        string path = Path.Combine(_rootDirectory, "order.csv");
        await File.WriteAllTextAsync(path, "ok");

        DurableFilesystemEvent? created = await WaitForEventAsync(harness.Events, path);
        Assert.NotNull(created);
        Assert.Equal(FilesystemEventKind.FileCreated, created.Kind);
        Assert.Equal(harness.WatchId, created.WatchId);
    }

    [Fact]
    public async Task PausedPollingSessionDoesNotEnqueueNewFiles()
    {
        await using WatchHarness harness = await WatchHarness.CreateAsync(_rootDirectory, _databasePath);
        await harness.Manager.ApplyActiveConfigurationAsync(CancellationToken.None);
        await Task.Delay(300);

        await harness.Manager.ApplyPauseAsync(harness.WatchId, CancellationToken.None);

        string path = Path.Combine(_rootDirectory, "ignored.csv");
        await File.WriteAllTextAsync(path, "nope");
        await Task.Delay(400);

        IReadOnlyList<DurableFilesystemEvent> recent = await harness.Events.GetRecentAsync(50, CancellationToken.None);
        Assert.DoesNotContain(recent, evt => evt.Path == path);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<DurableFilesystemEvent?> WaitForEventAsync(IFilesystemEventStore store, string path)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline)
        {
            IReadOnlyList<DurableFilesystemEvent> recent = await store.GetRecentAsync(50, CancellationToken.None);
            DurableFilesystemEvent? match = recent.FirstOrDefault(evt =>
                string.Equals(evt.Path, path, StringComparison.OrdinalIgnoreCase)
                && evt.Kind == FilesystemEventKind.FileCreated);
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(50);
        }

        return null;
    }

    private sealed class WatchHarness : IAsyncDisposable
    {
        private readonly SqlitePollingSnapshotStore _snapshots;

        private WatchHarness(
            WatchSessionManager manager,
            SqliteFilesystemEventStore events,
            SqlitePollingSnapshotStore snapshots,
            WatchId watchId)
        {
            Manager = manager;
            _snapshots = snapshots;
            Events = events;
            WatchId = watchId;
        }

        public WatchSessionManager Manager { get; }

        public SqliteFilesystemEventStore Events { get; }

        public WatchId WatchId { get; }

        public static async Task<WatchHarness> CreateAsync(string rootPath, string databasePath)
        {
            SqliteFilesystemEventStore events = new(databasePath, new SystemClock());
            await events.InitializeAsync(CancellationToken.None);

            WatchId watchId = WatchId.New();
            WatchDefinition watch = new(
                watchId,
                "Temp",
                rootPath,
                WatchMonitoringMode.Polling,
                new[] { FilesystemEventKind.FileCreated },
                null,
                ConfigurationObjectOwnership.LocalOwned);

            InMemoryConfigurationSource source = new();
            ConfigurationPackage package = new(
                new ConfigurationVersion(1),
                new[] { watch },
                Array.Empty<WorkflowDefinition>());
            await source.PromoteStagedConfigurationAsync(
                new StagedConfiguration(package, DateTimeOffset.UtcNow),
                DateTimeOffset.UtcNow,
                CancellationToken.None);

            SqlitePollingSnapshotStore snapshots = new(databasePath);
            PollingFilesystemMonitor polling = new(
                snapshots,
                new PollingMonitorOptions { Interval = TimeSpan.FromMilliseconds(100), Recursive = false },
                new SystemClock());

            WatchSessionManager manager = new(
                source,
                new MemoryWatchControlStore(),
                new FilesystemMonitorSelector(new IFilesystemMonitor[] { polling }),
                new DurableRawFilesystemEventSink(events, new NoOpMonitorContinuityReporter()),
                new FilesystemWatchRootAccessor(),
                new SystemClock());

            return new WatchHarness(manager, events, snapshots, watchId);
        }

        /// <summary>Files that exist during the first scan are the starting point, so they are not reported as new.</summary>
        public async Task WaitForFirstScanAsync()
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
            while (await _snapshots.LoadAsync(WatchId, timeout.Token) == DirectorySnapshotLoad.NotFound)
            {
                await Task.Delay(20, timeout.Token);
            }
        }

        public ValueTask DisposeAsync() => new(Manager.StopAllAsync(CancellationToken.None));
    }

    private sealed class MemoryWatchControlStore : IWatchControlStore
    {
        public Task SetPausedAsync(WatchId watchId, bool paused, DateTimeOffset updatedAtUtc, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<WatchControlState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
            => Task.FromResult<WatchControlState?>(null);

        public Task<IReadOnlyList<WatchControlState>> GetAllAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<WatchControlState>>(Array.Empty<WatchControlState>());
    }
}
