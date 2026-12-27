using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Reconciliation;

public sealed class SqliteReconciliationInventoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset Captured = new(2026, 8, 29, 8, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public SqliteReconciliationInventoryStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent-inventory.db");
    }

    [Fact]
    public async Task SaveThenLoadRoundTripsBaseline()
    {
        await MigrateAsync();
        SqliteReconciliationInventoryStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.SaveAsync(
            DirectorySnapshot.Create(watchId, Captured, new DirectorySnapshotEntry[]
            {
                new(@"C:\w\a.txt", false, 10, Captured),
                new(@"C:\w\sub", true, 0, Captured)
            }),
            CancellationToken.None);

        DirectorySnapshotLoad load = await store.LoadAsync(watchId, CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.Loaded, load.Status);
        Assert.Equal(2, load.Snapshot!.Entries.Count);
    }

    [Fact]
    public async Task LoadReturnsNotFoundWhenNoBaselineStored()
    {
        await MigrateAsync();
        SqliteReconciliationInventoryStore store = new(_databasePath);

        DirectorySnapshotLoad load = await store.LoadAsync(WatchId.New(), CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.NotFound, load.Status);
    }

    [Fact]
    public async Task LoadReturnsIncompatibleForUnsupportedFormatVersion()
    {
        await MigrateAsync();
        WatchId watchId = WatchId.New();

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO reconciliation_inventory (watch_id, format_version, captured_at_utc, entries_json)
            VALUES ($watchId, $version, '2026-08-29T08:00:00.0000000+00:00', '[]');
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$version", DirectorySnapshot.CurrentFormatVersion + 1);
        await command.ExecuteNonQueryAsync();

        DirectorySnapshotLoad load = await new SqliteReconciliationInventoryStore(_databasePath)
            .LoadAsync(watchId, CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.Incompatible, load.Status);
    }

    [Fact]
    public async Task ClearRemovesBaseline()
    {
        await MigrateAsync();
        SqliteReconciliationInventoryStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.SaveAsync(
            DirectorySnapshot.Create(watchId, Captured, Array.Empty<DirectorySnapshotEntry>()),
            CancellationToken.None);
        await store.ClearAsync(watchId, CancellationToken.None);

        DirectorySnapshotLoad load = await store.LoadAsync(watchId, CancellationToken.None);
        Assert.Equal(DirectorySnapshotLoadStatus.NotFound, load.Status);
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
