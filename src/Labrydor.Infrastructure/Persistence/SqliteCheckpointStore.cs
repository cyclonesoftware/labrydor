using Labrydor.Application.Persistence;
using Labrydor.Domain.Watches;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

public sealed class SqliteCheckpointStore : ICheckpointStore
{
    private readonly string _databasePath;

    public SqliteCheckpointStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task UpsertAsync(
        MonitoringCheckpoint checkpoint,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO monitoring_checkpoints (
                watch_id,
                provider,
                checkpoint_kind,
                checkpoint_value,
                updated_at_utc)
            VALUES (
                $watchId,
                $provider,
                $checkpointKind,
                $checkpointValue,
                $updatedAtUtc)
            ON CONFLICT(watch_id, provider, checkpoint_kind) DO UPDATE SET
                checkpoint_value = excluded.checkpoint_value,
                updated_at_utc = excluded.updated_at_utc;
            """;
        command.Parameters.AddWithValue("$watchId", checkpoint.WatchId.ToString());
        command.Parameters.AddWithValue("$provider", checkpoint.Provider);
        command.Parameters.AddWithValue("$checkpointKind", checkpoint.CheckpointKind);
        command.Parameters.AddWithValue("$checkpointValue", checkpoint.CheckpointValue);
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(checkpoint.UpdatedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<MonitoringCheckpoint?> GetAsync(
        WatchId watchId,
        string provider,
        string checkpointKind,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                watch_id,
                provider,
                checkpoint_kind,
                checkpoint_value,
                updated_at_utc
            FROM monitoring_checkpoints
            WHERE watch_id = $watchId
                AND provider = $provider
                AND checkpoint_kind = $checkpointKind;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$provider", provider);
        command.Parameters.AddWithValue("$checkpointKind", checkpointKind);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new MonitoringCheckpoint(
            new WatchId(Guid.Parse(reader.GetString(0))),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(4)));
    }
}
