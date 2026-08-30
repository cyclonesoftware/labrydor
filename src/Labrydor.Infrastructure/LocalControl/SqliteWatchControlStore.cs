using Labrydor.Application.LocalControl;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.LocalControl;

/// <summary>SQLite-backed pause/resume state for watches.</summary>
public sealed class SqliteWatchControlStore : IWatchControlStore
{
    private readonly string _databasePath;

    public SqliteWatchControlStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task SetPausedAsync(WatchId watchId, bool paused, DateTimeOffset updatedAtUtc, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO watch_control (watch_id, paused, updated_at_utc)
            VALUES ($watchId, $paused, $updatedAtUtc)
            ON CONFLICT(watch_id) DO UPDATE SET
                paused = excluded.paused,
                updated_at_utc = excluded.updated_at_utc;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$paused", paused ? 1 : 0);
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(updatedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WatchControlState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT watch_id, paused, updated_at_utc FROM watch_control WHERE watch_id = $watchId;";
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<WatchControlState>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT watch_id, paused, updated_at_utc FROM watch_control ORDER BY watch_id;";

        List<WatchControlState> states = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            states.Add(Map(reader));
        }

        return states;
    }

    private static WatchControlState Map(SqliteDataReader reader)
        => new(
            new WatchId(Guid.Parse(reader.GetString(0))),
            reader.GetInt32(1) != 0,
            SqliteLocalDatabase.ParseDateTime(reader.GetString(2)));
}
