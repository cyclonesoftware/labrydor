using Labrydor.Application.Persistence;
using Labrydor.Domain.Configuration;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

public sealed class SqliteLocalConfigurationStateStore : ILocalConfigurationStateStore
{
    private readonly string _databasePath;

    public SqliteLocalConfigurationStateStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task SetActiveVersionAsync(
        ConfigurationVersion version,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO local_configuration_state (
                id,
                active_version,
                activated_at_utc)
            VALUES (
                1,
                $activeVersion,
                $activatedAtUtc)
            ON CONFLICT(id) DO UPDATE SET
                active_version = excluded.active_version,
                activated_at_utc = excluded.activated_at_utc;
            """;
        command.Parameters.AddWithValue("$activeVersion", version.Value);
        command.Parameters.AddWithValue("$activatedAtUtc", SqliteLocalDatabase.FormatDateTime(activatedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConfigurationVersion?> GetActiveVersionAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT active_version
            FROM local_configuration_state
            WHERE id = 1;
            """;

        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

        return result is null || result == DBNull.Value
            ? null
            : new ConfigurationVersion(Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture));
    }
}
