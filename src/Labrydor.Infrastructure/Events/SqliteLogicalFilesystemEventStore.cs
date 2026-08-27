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
                correlation_key)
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
                $correlationKey)
            ON CONFLICT(id) DO UPDATE SET
                raw_event_id = excluded.raw_event_id,
                watch_id = excluded.watch_id,
                kind = excluded.kind,
                path = excluded.path,
                previous_path = excluded.previous_path,
                observed_at_utc = excluded.observed_at_utc,
                ready_at_utc = excluded.ready_at_utc,
                status = excluded.status,
                correlation_key = excluded.correlation_key;
            """;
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
                correlation_key
            FROM logical_filesystem_events
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", eventId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadLogicalEvent(reader);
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
            reader.IsDBNull(9) ? null : reader.GetString(9));
    }
}
