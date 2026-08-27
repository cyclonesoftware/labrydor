using Labrydor.Application.Events;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Events;

public sealed class SqliteLogicalFilesystemEventStoreTests : IDisposable
{
    private readonly string _databasePath;

    public SqliteLogicalFilesystemEventStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task LogicalEventsSurviveStoreRecreation()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        LogicalFilesystemEvent logicalEvent = new(
            LogicalFilesystemEventId.New(),
            null,
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            new DateTimeOffset(2026, 8, 25, 16, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 25, 16, 1, 0, TimeSpan.Zero),
            LogicalFilesystemEventStatus.Ready,
            "order.csv");

        SqliteLogicalFilesystemEventStore firstStore = new(_databasePath);
        await firstStore.UpsertAsync(logicalEvent, CancellationToken.None);

        SqliteLogicalFilesystemEventStore secondStore = new(_databasePath);
        LogicalFilesystemEvent? stored = await secondStore.GetAsync(logicalEvent.Id, CancellationToken.None);

        Assert.Equal(logicalEvent, stored);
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
