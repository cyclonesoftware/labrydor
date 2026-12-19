using System.Globalization;
using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Application.Persistence;
using Labrydor.Application.Time;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Events;

public sealed class SqliteFilesystemEventStore : IFilesystemEventStore
{
    private readonly string _databasePath;
    private readonly IClock _clock;
    private readonly ILocalDatabaseMigrator _migrator;

    public SqliteFilesystemEventStore(string databasePath, IClock clock)
        : this(databasePath, clock, new SqliteLocalDatabaseMigrator(databasePath))
    {
    }

    public SqliteFilesystemEventStore(
        string databasePath,
        IClock clock,
        ILocalDatabaseMigrator migrator)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
        _clock = clock;
        _migrator = migrator;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _migrator.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> RecoverProcessingAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE filesystem_events SET status = $pending WHERE status = $processing;";
        command.Parameters.AddWithValue("$pending", (int)DurableFilesystemEventStatus.Pending);
        command.Parameters.AddWithValue("$processing", (int)DurableFilesystemEventStatus.Processing);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DurableFilesystemEvent> EnqueueAsync(
        NewFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filesystemEvent);

        FilesystemEventId eventId = FilesystemEventId.New();
        DateTimeOffset recordedAtUtc = _clock.UtcNow;

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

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
                $previousPath,
                $observedAtUtc,
                $recordedAtUtc,
                $status,
                0);

            SELECT sequence
            FROM filesystem_events
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString());
        command.Parameters.AddWithValue("$watchId", filesystemEvent.WatchId.ToString());
        command.Parameters.AddWithValue("$kind", (int)filesystemEvent.Kind);
        command.Parameters.AddWithValue("$path", filesystemEvent.Path);
        command.Parameters.AddWithValue("$previousPath", (object?)filesystemEvent.PreviousPath ?? DBNull.Value);
        command.Parameters.AddWithValue("$observedAtUtc", SqliteLocalDatabase.FormatDateTime(filesystemEvent.ObservedAtUtc));
        command.Parameters.AddWithValue("$recordedAtUtc", SqliteLocalDatabase.FormatDateTime(recordedAtUtc));
        command.Parameters.AddWithValue("$status", (int)DurableFilesystemEventStatus.Pending);

        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        long sequence = Convert.ToInt64(result, CultureInfo.InvariantCulture);

        return new DurableFilesystemEvent(
            sequence,
            eventId,
            filesystemEvent.WatchId,
            filesystemEvent.Kind,
            filesystemEvent.Path,
            filesystemEvent.PreviousPath,
            filesystemEvent.ObservedAtUtc,
            recordedAtUtc,
            DurableFilesystemEventStatus.Pending,
            0,
            null);
    }

    public async Task<IReadOnlyList<DurableFilesystemEvent>> GetPendingAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                sequence,
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts,
                last_error
            FROM filesystem_events
            WHERE status = $status
            ORDER BY sequence
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$status", (int)DurableFilesystemEventStatus.Pending);
        command.Parameters.AddWithValue("$limit", limit);

        List<DurableFilesystemEvent> events = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadEvent(reader));
        }

        return events;
    }

    public async Task<IReadOnlyList<DurableFilesystemEvent>> ClaimPendingAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            UPDATE filesystem_events
            SET status = $processingStatus,
                attempts = attempts + 1,
                last_error = NULL
            WHERE sequence IN (
                SELECT sequence
                FROM filesystem_events
                WHERE status = $pendingStatus
                ORDER BY sequence
                LIMIT $limit
            )
            RETURNING
                sequence,
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts,
                last_error;
            """;
        command.Parameters.AddWithValue("$processingStatus", (int)DurableFilesystemEventStatus.Processing);
        command.Parameters.AddWithValue("$pendingStatus", (int)DurableFilesystemEventStatus.Pending);
        command.Parameters.AddWithValue("$limit", limit);

        List<DurableFilesystemEvent> events = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadEvent(reader));
        }

        await reader.DisposeAsync().ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return events;
    }

    public async Task MarkProcessedAsync(
        FilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE filesystem_events
            SET status = $status,
                last_error = NULL
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$status", (int)DurableFilesystemEventStatus.Processed);
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkFailedAsync(
        FilesystemEventId eventId,
        string error,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            throw new ArgumentException("Error must not be blank.", nameof(error));
        }

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE filesystem_events
            SET status = $status,
                last_error = $lastError
            WHERE id = $id AND status != $processed;
            """;
        command.Parameters.AddWithValue("$status", (int)DurableFilesystemEventStatus.Failed);
        command.Parameters.AddWithValue("$lastError", error.Trim());
        command.Parameters.AddWithValue("$processed", (int)DurableFilesystemEventStatus.Processed);
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<FilesystemEventStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        long pending = 0;
        long processing = 0;
        long processed = 0;
        long failed = 0;

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT status, COUNT(*)
            FROM filesystem_events
            GROUP BY status;
            """;

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            DurableFilesystemEventStatus status = (DurableFilesystemEventStatus)reader.GetInt32(0);
            long count = reader.GetInt64(1);

            switch (status)
            {
                case DurableFilesystemEventStatus.Pending:
                    pending = count;
                    break;
                case DurableFilesystemEventStatus.Processing:
                    processing = count;
                    break;
                case DurableFilesystemEventStatus.Processed:
                    processed = count;
                    break;
                case DurableFilesystemEventStatus.Failed:
                    failed = count;
                    break;
            }
        }

        return new FilesystemEventStoreSummary(pending, processing, processed, failed);
    }

    public async Task<DurableFilesystemEvent?> GetAsync(
        FilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                sequence,
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts,
                last_error
            FROM filesystem_events
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadEvent(reader);
    }

    public async Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                sequence,
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts,
                last_error
            FROM filesystem_events
            ORDER BY sequence DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        List<DurableFilesystemEvent> events = new();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadEvent(reader));
        }

        return events;
    }

    public async Task<HistoryPage<DurableFilesystemEvent>> QueryAsync(
        RawEventHistoryQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        int pageSize = Math.Clamp(query.PageSize, 1, 500);
        int page = Math.Max(1, query.Page);
        int offset = (page - 1) * pageSize;

        await using SqliteConnection connection = OpenConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        List<string> conditions = new();

        if (query.WatchId is { } watchId)
        {
            conditions.Add("watch_id = $watchId");
            command.Parameters.AddWithValue("$watchId", watchId.ToString());
        }

        if (query.Status is { } status)
        {
            conditions.Add("status = $status");
            command.Parameters.AddWithValue("$status", (int)status);
        }

        if (!string.IsNullOrWhiteSpace(query.PathContains))
        {
            conditions.Add("path LIKE $path ESCAPE '\\'");
            command.Parameters.AddWithValue("$path", $"%{EscapeLike(query.PathContains.Trim())}%");
        }

        if (query.FromUtc is { } fromUtc)
        {
            conditions.Add("observed_at_utc >= $fromUtc");
            command.Parameters.AddWithValue("$fromUtc", SqliteLocalDatabase.FormatDateTime(fromUtc));
        }

        if (query.ToUtc is { } toUtc)
        {
            conditions.Add("observed_at_utc <= $toUtc");
            command.Parameters.AddWithValue("$toUtc", SqliteLocalDatabase.FormatDateTime(toUtc));
        }

        string where = conditions.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", conditions)}";
        command.CommandText =
            $"""
            SELECT
                sequence,
                id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                recorded_at_utc,
                status,
                attempts,
                last_error
            FROM filesystem_events
            {where}
            ORDER BY sequence DESC
            LIMIT $limit OFFSET $offset;
            """;
        command.Parameters.AddWithValue("$limit", pageSize + 1);
        command.Parameters.AddWithValue("$offset", offset);

        List<DurableFilesystemEvent> events = new();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadEvent(reader));
        }

        bool hasMore = events.Count > pageSize;
        if (hasMore)
        {
            events.RemoveAt(events.Count - 1);
        }

        return new HistoryPage<DurableFilesystemEvent>(events, page, pageSize, hasMore);
    }

    private SqliteConnection OpenConnection()
        => SqliteLocalDatabase.OpenConnection(_databasePath);

    private static string EscapeLike(string value)
        => value
            .Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);

    private static DurableFilesystemEvent ReadEvent(SqliteDataReader reader)
    {
        return new DurableFilesystemEvent(
            reader.GetInt64(0),
            new FilesystemEventId(Guid.Parse(reader.GetString(1))),
            new WatchId(Guid.Parse(reader.GetString(2))),
            (FilesystemEventKind)reader.GetInt32(3),
            reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(7)),
            (DurableFilesystemEventStatus)reader.GetInt32(8),
            reader.GetInt32(9),
            reader.IsDBNull(10) ? null : reader.GetString(10));
    }
}
