using Labrydor.Application.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

public sealed class SqliteOutboundExportStateStore : IOutboundExportStateStore
{
    private readonly string _databasePath;

    public SqliteOutboundExportStateStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task UpsertAsync(
        OutboundExportState exportState,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(exportState);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO outbound_export_state (
                stream_name,
                cursor_value,
                updated_at_utc,
                last_error)
            VALUES (
                $streamName,
                $cursorValue,
                $updatedAtUtc,
                $lastError)
            ON CONFLICT(stream_name) DO UPDATE SET
                cursor_value = excluded.cursor_value,
                updated_at_utc = excluded.updated_at_utc,
                last_error = excluded.last_error;
            """;
        command.Parameters.AddWithValue("$streamName", exportState.StreamName);
        command.Parameters.AddWithValue("$cursorValue", exportState.CursorValue);
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(exportState.UpdatedAtUtc));
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$lastError", exportState.LastError);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OutboundExportState?> GetAsync(
        string streamName,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                stream_name,
                cursor_value,
                updated_at_utc,
                last_error
            FROM outbound_export_state
            WHERE stream_name = $streamName;
            """;
        command.Parameters.AddWithValue("$streamName", streamName);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new OutboundExportState(
            reader.GetString(0),
            reader.GetString(1),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(2)),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }
}
