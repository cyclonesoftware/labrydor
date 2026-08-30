using Labrydor.Application.Events;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Events;

public sealed class SqliteLogicalFilesystemEventStore : ILogicalFilesystemEventStore
{
    private readonly string _databasePath;

    public SqliteLogicalFilesystemEventStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task UpsertAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(logicalEvent);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO logical_filesystem_events (
                id,
                raw_event_id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                ready_at_utc,
                status,
                correlation_key,
                correlation_id,
                readiness_checked_at_utc,
                readiness_observed_length,
                readiness_observed_last_write_utc,
                readiness_attempts,
                readiness_last_error)
            VALUES (
                $id,
                $rawEventId,
                $watchId,
                $kind,
                $path,
                $previousPath,
                $observedAtUtc,
                $readyAtUtc,
                $status,
                $correlationKey,
                $correlationId,
                $readinessCheckedAtUtc,
                $readinessObservedLength,
                $readinessObservedLastWriteUtc,
                $readinessAttempts,
                $readinessLastError)
            ON CONFLICT(id) DO UPDATE SET
                raw_event_id = excluded.raw_event_id,
                watch_id = excluded.watch_id,
                kind = excluded.kind,
                path = excluded.path,
                previous_path = excluded.previous_path,
                observed_at_utc = excluded.observed_at_utc,
                ready_at_utc = excluded.ready_at_utc,
                status = excluded.status,
                correlation_key = excluded.correlation_key,
                correlation_id = excluded.correlation_id,
                readiness_checked_at_utc = excluded.readiness_checked_at_utc,
                readiness_observed_length = excluded.readiness_observed_length,
                readiness_observed_last_write_utc = excluded.readiness_observed_last_write_utc,
                readiness_attempts = excluded.readiness_attempts,
                readiness_last_error = excluded.readiness_last_error;
            """;
        AddLogicalEventParameters(command, logicalEvent);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<LogicalFilesystemEvent?> GetAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString());

        return await ReadSingleOrDefaultAsync(command, cancellationToken).ConfigureAwait(false);
    }

    public async Task<LogicalFilesystemEvent?> GetPendingByCorrelationKeyAsync(
        WatchId watchId,
        string correlationKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(correlationKey))
        {
            throw new ArgumentException("Correlation key must not be blank.", nameof(correlationKey));
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            WHERE watch_id = $watchId
                AND correlation_key = $correlationKey
                AND status = $status
            ORDER BY sequence DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$correlationKey", correlationKey);
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Pending);

        return await ReadSingleOrDefaultAsync(command, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LogicalFilesystemEvent>> GetPendingReadyCandidatesAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            WHERE status = $status
                AND ready_at_utc <= $dueAtUtc
            ORDER BY sequence
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Pending);
        command.Parameters.AddWithValue("$dueAtUtc", SqliteLocalDatabase.FormatDateTime(dueAtUtc));
        command.Parameters.AddWithValue("$limit", limit);

        List<LogicalFilesystemEvent> events = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadLogicalEvent(reader));
        }

        return events;
    }

    public async Task MarkReadyAsync(
        LogicalFilesystemEventId eventId,
        DateTimeOffset readyAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE logical_filesystem_events
            SET status = $status,
                ready_at_utc = $readyAtUtc,
                readiness_last_error = NULL
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Ready);
        command.Parameters.AddWithValue("$readyAtUtc", SqliteLocalDatabase.FormatDateTime(readyAtUtc));
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LogicalFilesystemEvent>> GetReadyForDispatchAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            WHERE status = $status
            ORDER BY sequence
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Ready);
        command.Parameters.AddWithValue("$limit", limit);

        List<LogicalFilesystemEvent> events = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadLogicalEvent(reader));
        }

        return events;
    }

    public async Task MarkDispatchedAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE logical_filesystem_events
            SET status = $status
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Dispatched);
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkFilteredAsync(
        LogicalFilesystemEventId eventId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Reason must not be blank.", nameof(reason));
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE logical_filesystem_events
            SET status = $status,
                readiness_last_error = $reason
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Filtered);
        command.Parameters.AddWithValue("$reason", reason.Trim());
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkFailedAsync(
        LogicalFilesystemEventId eventId,
        string error,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            throw new ArgumentException("Error must not be blank.", nameof(error));
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE logical_filesystem_events
            SET status = $status,
                readiness_last_error = $error
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$status", (int)LogicalFilesystemEventStatus.Failed);
        command.Parameters.AddWithValue("$error", error.Trim());
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AddSourceRawEventAsync(
        LogicalFilesystemEventId logicalEventId,
        FilesystemEventId rawEventId,
        DateTimeOffset recordedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT OR IGNORE INTO logical_filesystem_event_sources (
                logical_event_id,
                raw_event_id,
                recorded_at_utc)
            VALUES (
                $logicalEventId,
                $rawEventId,
                $recordedAtUtc);
            """;
        command.Parameters.AddWithValue("$logicalEventId", logicalEventId.ToString());
        command.Parameters.AddWithValue("$rawEventId", rawEventId.ToString());
        command.Parameters.AddWithValue("$recordedAtUtc", SqliteLocalDatabase.FormatDateTime(recordedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<FilesystemEventId>> GetSourceRawEventIdsAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT raw_event_id
            FROM logical_filesystem_event_sources
            WHERE logical_event_id = $logicalEventId
            ORDER BY recorded_at_utc, raw_event_id;
            """;
        command.Parameters.AddWithValue("$logicalEventId", logicalEventId.ToString());

        List<FilesystemEventId> rawEventIds = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rawEventIds.Add(new FilesystemEventId(Guid.Parse(reader.GetString(0))));
        }

        return rawEventIds;
    }

    public async Task<IReadOnlyList<LogicalFilesystemEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            ORDER BY sequence DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        List<LogicalFilesystemEvent> events = new();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(ReadLogicalEvent(reader));
        }

        return events;
    }

    public async Task<LogicalFilesystemEvent?> GetBySourceRawEventIdAsync(
        FilesystemEventId rawEventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            $"""
            {SelectLogicalEventColumns()}
            WHERE id IN (
                SELECT logical_event_id
                FROM logical_filesystem_event_sources
                WHERE raw_event_id = $rawEventId
            )
            ORDER BY sequence DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$rawEventId", rawEventId.ToString());

        return await ReadSingleOrDefaultAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static void AddLogicalEventParameters(
        SqliteCommand command,
        LogicalFilesystemEvent logicalEvent)
    {
        command.Parameters.AddWithValue("$id", logicalEvent.Id.ToString());
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$rawEventId", logicalEvent.RawEventId?.ToString());
        command.Parameters.AddWithValue("$watchId", logicalEvent.WatchId.ToString());
        command.Parameters.AddWithValue("$kind", (int)logicalEvent.Kind);
        command.Parameters.AddWithValue("$path", logicalEvent.Path);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$previousPath", logicalEvent.PreviousPath);
        command.Parameters.AddWithValue("$observedAtUtc", SqliteLocalDatabase.FormatDateTime(logicalEvent.ObservedAtUtc));
        command.Parameters.AddWithValue("$readyAtUtc", SqliteLocalDatabase.FormatDateTime(logicalEvent.ReadyAtUtc));
        command.Parameters.AddWithValue("$status", (int)logicalEvent.Status);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$correlationKey", logicalEvent.CorrelationKey);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$correlationId", logicalEvent.CorrelationId);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$readinessCheckedAtUtc", logicalEvent.ReadinessCheckedAtUtc);
        command.Parameters.AddWithValue(
            "$readinessObservedLength",
            logicalEvent.ReadinessObservedLength.HasValue
                ? logicalEvent.ReadinessObservedLength.Value
                : (object)DBNull.Value);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$readinessObservedLastWriteUtc", logicalEvent.ReadinessObservedLastWriteUtc);
        command.Parameters.AddWithValue("$readinessAttempts", logicalEvent.ReadinessAttempts);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$readinessLastError", logicalEvent.ReadinessLastError);
    }

    private static async Task<LogicalFilesystemEvent?> ReadSingleOrDefaultAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadLogicalEvent(reader);
    }

    private static string SelectLogicalEventColumns()
    {
        return
            """
            SELECT
                id,
                raw_event_id,
                watch_id,
                kind,
                path,
                previous_path,
                observed_at_utc,
                ready_at_utc,
                status,
                correlation_key,
                correlation_id,
                readiness_checked_at_utc,
                readiness_observed_length,
                readiness_observed_last_write_utc,
                readiness_attempts,
                readiness_last_error
            FROM logical_filesystem_events
            """;
    }

    private static LogicalFilesystemEvent ReadLogicalEvent(SqliteDataReader reader)
    {
        return new LogicalFilesystemEvent(
            new LogicalFilesystemEventId(Guid.Parse(reader.GetString(0))),
            reader.IsDBNull(1) ? null : new FilesystemEventId(Guid.Parse(reader.GetString(1))),
            new WatchId(Guid.Parse(reader.GetString(2))),
            (FilesystemEventKind)reader.GetInt32(3),
            reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(7)),
            (LogicalFilesystemEventStatus)reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(11)),
            reader.IsDBNull(12) ? null : reader.GetInt64(12),
            reader.IsDBNull(13) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(13)),
            reader.GetInt32(14),
            reader.IsDBNull(15) ? null : reader.GetString(15));
    }
}
