using Labrydor.Application.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

public sealed class SqliteAuditEventStore : IAuditEventStore
{
    private readonly string _databasePath;

    public SqliteAuditEventStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task AppendAsync(
        AuditEvent auditEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO audit_events (
                id,
                actor,
                action,
                target,
                previous_value,
                new_value,
                recorded_at_utc,
                source)
            VALUES (
                $id,
                $actor,
                $action,
                $target,
                $previousValue,
                $newValue,
                $recordedAtUtc,
                $source);
            """;
        command.Parameters.AddWithValue("$id", auditEvent.Id.ToString("D"));
        command.Parameters.AddWithValue("$actor", auditEvent.Actor);
        command.Parameters.AddWithValue("$action", auditEvent.Action);
        command.Parameters.AddWithValue("$target", auditEvent.Target);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$previousValue", auditEvent.PreviousValue);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$newValue", auditEvent.NewValue);
        command.Parameters.AddWithValue("$recordedAtUtc", SqliteLocalDatabase.FormatDateTime(auditEvent.RecordedAtUtc));
        command.Parameters.AddWithValue("$source", auditEvent.Source);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditEvent>> GetRecentAsync(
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
            """
            SELECT
                id,
                actor,
                action,
                target,
                previous_value,
                new_value,
                recorded_at_utc,
                source
            FROM audit_events
            ORDER BY sequence DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        List<AuditEvent> auditEvents = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            auditEvents.Add(
                new AuditEvent(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
                    reader.GetString(7)));
        }

        return auditEvents;
    }
}
