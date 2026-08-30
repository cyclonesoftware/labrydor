using Labrydor.Application.Events;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Events;

public sealed class SqliteLogicalFilesystemEventDispatchTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public SqliteLogicalFilesystemEventDispatchTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task GetReadyForDispatchReturnsOnlyReadyEvents()
    {
        await MigrateAsync();
        SqliteLogicalFilesystemEventStore store = new(_databasePath);

        LogicalFilesystemEventId readyId = await AddAsync(store, LogicalFilesystemEventStatus.Ready);
        await AddAsync(store, LogicalFilesystemEventStatus.Pending);
        await AddAsync(store, LogicalFilesystemEventStatus.Dispatched);

        IReadOnlyList<LogicalFilesystemEvent> ready = await store.GetReadyForDispatchAsync(50, CancellationToken.None);

        LogicalFilesystemEvent single = Assert.Single(ready);
        Assert.Equal(readyId, single.Id);
    }

    [Fact]
    public async Task MarkDispatchedAndFilteredTransitionStatus()
    {
        await MigrateAsync();
        SqliteLogicalFilesystemEventStore store = new(_databasePath);

        LogicalFilesystemEventId dispatched = await AddAsync(store, LogicalFilesystemEventStatus.Ready);
        LogicalFilesystemEventId filtered = await AddAsync(store, LogicalFilesystemEventStatus.Ready);

        await store.MarkDispatchedAsync(dispatched, CancellationToken.None);
        await store.MarkFilteredAsync(filtered, "excluded by extension", CancellationToken.None);

        Assert.Equal(LogicalFilesystemEventStatus.Dispatched, (await store.GetAsync(dispatched, CancellationToken.None))!.Status);

        LogicalFilesystemEvent? filteredEvent = await store.GetAsync(filtered, CancellationToken.None);
        Assert.Equal(LogicalFilesystemEventStatus.Filtered, filteredEvent!.Status);
        Assert.Equal("excluded by extension", filteredEvent.ReadinessLastError);
    }

    private async Task<LogicalFilesystemEventId> AddAsync(
        SqliteLogicalFilesystemEventStore store,
        LogicalFilesystemEventStatus status)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();
        await store.UpsertAsync(
            new LogicalFilesystemEvent(
                id,
                null,
                WatchId.New(),
                FilesystemEventKind.FileCreated,
                @"C:\Incoming\a.csv",
                null,
                Now,
                Now,
                status,
                "a.csv"),
            CancellationToken.None);
        return id;
    }

    private async Task MigrateAsync()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);

        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
