using Labrydor.Application.LocalControl;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.LocalControl;

public sealed class SqliteLocalNetworkSettingsStore : ILocalNetworkSettingsStore
{
    private readonly string _databasePath;

    public SqliteLocalNetworkSettingsStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public static LocalNetworkBindingSettings TryReadOrDefault(string databasePath)
    {
        // This runs before the Agent owns the database. A database that cannot be opened gives the defaults here, and
        // stops the Agent later, when it prepares the database.
        if (string.IsNullOrWhiteSpace(databasePath) || !AgentDatabaseEncryption.CanOpen(databasePath))
        {
            return new LocalNetworkBindingSettings(false, false, 5075);
        }

        try
        {
            using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(databasePath);
            connection.Open();

            using SqliteCommand command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT bind_ui_external, bind_api_external, listen_port
                FROM local_network_settings
                WHERE id = 1;
                """;

            using SqliteDataReader reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return new LocalNetworkBindingSettings(false, false, 5075);
            }

            return new LocalNetworkBindingSettings(
                reader.GetInt32(0) != 0,
                reader.GetInt32(1) != 0,
                reader.GetInt32(2));
        }
        catch (SqliteException)
        {
            return new LocalNetworkBindingSettings(false, false, 5075);
        }
    }

    public async Task<LocalNetworkBindingSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT bind_ui_external, bind_api_external, listen_port
            FROM local_network_settings
            WHERE id = 1;
            """;

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return new LocalNetworkBindingSettings(false, false, 5075);
        }

        return new LocalNetworkBindingSettings(
            reader.GetInt32(0) != 0,
            reader.GetInt32(1) != 0,
            reader.GetInt32(2));
    }

    public async Task SaveAsync(
        LocalNetworkBindingSettings settings,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO local_network_settings (id, bind_ui_external, bind_api_external, listen_port, updated_at_utc)
            VALUES (1, $bindUiExternal, $bindApiExternal, $listenPort, $updatedAtUtc)
            ON CONFLICT(id) DO UPDATE SET
                bind_ui_external = excluded.bind_ui_external,
                bind_api_external = excluded.bind_api_external,
                listen_port = excluded.listen_port,
                updated_at_utc = excluded.updated_at_utc;
            """;
        command.Parameters.AddWithValue("$bindUiExternal", settings.BindWebUiAllInterfaces ? 1 : 0);
        command.Parameters.AddWithValue("$bindApiExternal", settings.BindApiAllInterfaces ? 1 : 0);
        command.Parameters.AddWithValue("$listenPort", settings.ListenPort);
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(updatedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
