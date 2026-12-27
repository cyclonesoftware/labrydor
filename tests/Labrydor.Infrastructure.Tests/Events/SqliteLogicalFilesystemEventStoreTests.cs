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
            "order.csv",
            "correlation-1",
            new DateTimeOffset(2026, 8, 25, 16, 0, 30, TimeSpan.Zero),
            1024,
            new DateTimeOffset(2026, 8, 25, 16, 0, 10, TimeSpan.Zero),
            2,
            "waiting for quiet period");

        SqliteLogicalFilesystemEventStore firstStore = new(_databasePath);
        await firstStore.UpsertAsync(logicalEvent, CancellationToken.None);

        SqliteLogicalFilesystemEventStore secondStore = new(_databasePath);
        LogicalFilesystemEvent? stored = await secondStore.GetAsync(logicalEvent.Id, CancellationToken.None);

        Assert.Equal(logicalEvent, stored);
    }

    [Fact]
    public async Task PendingCorrelationCanBeLoadedAndSourceRawEventsSurviveStoreRecreation()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        WatchId watchId = WatchId.New();
        FilesystemEventId firstRawEventId = await InsertRawEventAsync(watchId);
        FilesystemEventId secondRawEventId = await InsertRawEventAsync(watchId);
        LogicalFilesystemEvent logicalEvent = new(
            LogicalFilesystemEventId.New(),
            firstRawEventId,
            watchId,
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            new DateTimeOffset(2026, 8, 29, 16, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 29, 16, 0, 5, TimeSpan.Zero),
            LogicalFilesystemEventStatus.Pending,
            @"C:\INCOMING\ORDER.CSV",
            "correlation-2");

        SqliteLogicalFilesystemEventStore firstStore = new(_databasePath);
        await firstStore.UpsertAsync(logicalEvent, CancellationToken.None);
        await firstStore.AddSourceRawEventAsync(logicalEvent.Id, firstRawEventId, logicalEvent.ObservedAtUtc, CancellationToken.None);
        await firstStore.AddSourceRawEventAsync(logicalEvent.Id, secondRawEventId, logicalEvent.ObservedAtUtc.AddSeconds(1), CancellationToken.None);

        SqliteLogicalFilesystemEventStore secondStore = new(_databasePath);
        LogicalFilesystemEvent? correlated = await secondStore.GetPendingByCorrelationKeyAsync(
            watchId,
            logicalEvent.CorrelationKey!,
            CancellationToken.None);
        IReadOnlyList<FilesystemEventId> sourceIds = await secondStore.GetSourceRawEventIdsAsync(
            logicalEvent.Id,
            CancellationToken.None);

        Assert.Equal(logicalEvent, correlated);
        Assert.Equal(new[] { firstRawEventId, secondRawEventId }, sourceIds);
    }

    [Fact]
    public async Task PendingReadyCandidatesReturnOnlyDueEvents()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 8, 29, 16, 0, 0, TimeSpan.Zero);
        LogicalFilesystemEvent due = CreatePendingEvent(now.AddSeconds(-1));
        LogicalFilesystemEvent later = CreatePendingEvent(now.AddSeconds(1));
        SqliteLogicalFilesystemEventStore store = new(_databasePath);
        await store.UpsertAsync(due, CancellationToken.None);
        await store.UpsertAsync(later, CancellationToken.None);

        IReadOnlyList<LogicalFilesystemEvent> candidates = await store.GetPendingReadyCandidatesAsync(
            now,
            10,
            CancellationToken.None);

        LogicalFilesystemEvent candidate = Assert.Single(candidates);
        Assert.Equal(due.Id, candidate.Id);
    }

    [Fact]
    public async Task GetBySourceRawEventIdFindsTheLogicalEvent()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        WatchId watchId = WatchId.New();
        FilesystemEventId rawEventId = await InsertRawEventAsync(watchId);
        LogicalFilesystemEvent logicalEvent = new(
            LogicalFilesystemEventId.New(),
            rawEventId,
            watchId,
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            new DateTimeOffset(2026, 8, 30, 16, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 30, 16, 0, 5, TimeSpan.Zero),
            LogicalFilesystemEventStatus.Ready,
            @"C:\INCOMING\ORDER.CSV",
            "correlation-history");

        SqliteLogicalFilesystemEventStore store = new(_databasePath);
        await store.UpsertAsync(logicalEvent, CancellationToken.None);
        await store.AddSourceRawEventAsync(logicalEvent.Id, rawEventId, logicalEvent.ObservedAtUtc, CancellationToken.None);

        LogicalFilesystemEvent? found = await store.GetBySourceRawEventIdAsync(rawEventId, CancellationToken.None);
        IReadOnlyList<LogicalFilesystemEvent> recent = await store.GetRecentAsync(10, CancellationToken.None);

        Assert.Equal(logicalEvent.Id, found!.Id);
        Assert.Equal(logicalEvent.Id, Assert.Single(recent).Id);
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

    private async Task<FilesystemEventId> InsertRawEventAsync(WatchId watchId)
    {
        FilesystemEventId rawEventId = FilesystemEventId.New();

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO filesystem_events (
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts)
            VALUES (
                $id,
                $watchId,
                $kind,
                $path,
                NULL,
                $observedAtUtc,
                $recordedAtUtc,
                $status,
                0);
            """;
        command.Parameters.AddWithValue("$id", rawEventId.ToString());
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$kind", (int)FilesystemEventKind.FileCreated);
        command.Parameters.AddWithValue("$path", @"C:\Incoming\order.csv");
        command.Parameters.AddWithValue("$observedAtUtc", "2026-08-29T16:00:00.0000000+00:00");
        command.Parameters.AddWithValue("$recordedAtUtc", "2026-08-29T16:00:00.0000000+00:00");
        command.Parameters.AddWithValue("$status", (int)DurableFilesystemEventStatus.Processed);
        await command.ExecuteNonQueryAsync();

        return rawEventId;
    }

    private static LogicalFilesystemEvent CreatePendingEvent(DateTimeOffset readyAtUtc)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();

        return new LogicalFilesystemEvent(
            id,
            null,
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            readyAtUtc.AddSeconds(-5),
            readyAtUtc,
            LogicalFilesystemEventStatus.Pending,
            id.ToString(),
            id.ToString());
    }
}
