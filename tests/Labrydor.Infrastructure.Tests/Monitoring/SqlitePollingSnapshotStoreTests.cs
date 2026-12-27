using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Monitoring;

public sealed class SqlitePollingSnapshotStoreTests : IDisposable
{
    private readonly string _databasePath;

    public SqlitePollingSnapshotStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent-snapshots.db");
    }

    [Fact]
    public async Task SaveThenLoadRoundTripsEntries()
    {
        await MigrateAsync();
        SqlitePollingSnapshotStore store = new(_databasePath);
        WatchId watchId = WatchId.New();
        DateTimeOffset captured = new(2026, 8, 27, 8, 0, 0, TimeSpan.Zero);

        DirectorySnapshot snapshot = DirectorySnapshot.Create(
            watchId,
            captured,
            new DirectorySnapshotEntry[]
            {
                new(@"C:\w\a.txt", false, 10, captured),
                new(@"C:\w\sub", true, 0, captured)
            });

        await store.SaveAsync(snapshot, CancellationToken.None);

        DirectorySnapshotLoad load = await store.LoadAsync(watchId, CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.Loaded, load.Status);
        Assert.Equal(2, load.Snapshot!.Entries.Count);
        Assert.Contains(load.Snapshot.Entries, e => e.Path == @"C:\w\a.txt" && e.Length == 10 && !e.IsDirectory);
        Assert.Contains(load.Snapshot.Entries, e => e.Path == @"C:\w\sub" && e.IsDirectory);
    }

    [Fact]
    public async Task SaveOverwritesExistingSnapshot()
    {
        await MigrateAsync();
        SqlitePollingSnapshotStore store = new(_databasePath);
        WatchId watchId = WatchId.New();
        DateTimeOffset captured = new(2026, 8, 27, 8, 0, 0, TimeSpan.Zero);

        await store.SaveAsync(
            DirectorySnapshot.Create(watchId, captured, new DirectorySnapshotEntry[] { new(@"C:\w\a.txt", false, 1, captured) }),
            CancellationToken.None);
        await store.SaveAsync(
            DirectorySnapshot.Create(watchId, captured, new DirectorySnapshotEntry[] { new(@"C:\w\b.txt", false, 2, captured) }),
            CancellationToken.None);

        DirectorySnapshotLoad load = await store.LoadAsync(watchId, CancellationToken.None);
        DirectorySnapshotEntry entry = Assert.Single(load.Snapshot!.Entries);
        Assert.Equal(@"C:\w\b.txt", entry.Path);
    }

    [Fact]
    public async Task LoadReturnsNotFoundWhenNoSnapshotStored()
    {
        await MigrateAsync();
        SqlitePollingSnapshotStore store = new(_databasePath);

        DirectorySnapshotLoad load = await store.LoadAsync(WatchId.New(), CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.NotFound, load.Status);
        Assert.Null(load.Snapshot);
    }

    [Fact]
    public async Task LoadReturnsIncompatibleForUnsupportedFormatVersion()
    {
        await MigrateAsync();
        WatchId watchId = WatchId.New();

        // Simulate a snapshot written by a newer/older shape than the current format version.
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO monitoring_snapshots (watch_id, provider, format_version, captured_at_utc, entries_json)
            VALUES ($watchId, 'Polling', $version, '2026-08-27T08:00:00.0000000+00:00', '[]');
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$version", DirectorySnapshot.CurrentFormatVersion + 1);
        await command.ExecuteNonQueryAsync();

        DirectorySnapshotLoad load = await new SqlitePollingSnapshotStore(_databasePath)
            .LoadAsync(watchId, CancellationToken.None);

        Assert.Equal(DirectorySnapshotLoadStatus.Incompatible, load.Status);
    }

    [Fact]
    public async Task ClearRemovesSnapshot()
    {
        await MigrateAsync();
        SqlitePollingSnapshotStore store = new(_databasePath);
        WatchId watchId = WatchId.New();
        DateTimeOffset captured = new(2026, 8, 27, 8, 0, 0, TimeSpan.Zero);

        await store.SaveAsync(
            DirectorySnapshot.Create(watchId, captured, Array.Empty<DirectorySnapshotEntry>()),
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
