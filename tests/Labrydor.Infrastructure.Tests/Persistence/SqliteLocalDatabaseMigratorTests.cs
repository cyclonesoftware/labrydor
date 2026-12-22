using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Persistence;

public sealed class SqliteLocalDatabaseMigratorTests : IDisposable
{
    private readonly string _databasePath;

    public SqliteLocalDatabaseMigratorTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task MigrateAsyncAppliesFirstSchemaVersion()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);

        await migrator.MigrateAsync(CancellationToken.None);
        await migrator.MigrateAsync(CancellationToken.None);

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();

        int version = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 1;");
        int tableCount = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'workflow_executions';");

        Assert.Equal(1, version);
        Assert.Equal(1, tableCount);
    }

    [Fact]
    public async Task MigrateAsyncAppliesReconciliationSchema()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);

        await migrator.MigrateAsync(CancellationToken.None);

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();

        int version = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 3;");
        int stateTable = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'watch_reconciliation_state';");
        int inventoryTable = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'reconciliation_inventory';");

        Assert.Equal(3, version);
        Assert.Equal(1, stateTable);
        Assert.Equal(1, inventoryTable);
    }

    [Fact]
    public async Task MigrateAsyncAppliesEventCorrelationSchema()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);

        await migrator.MigrateAsync(CancellationToken.None);

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();

        int version = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 4;");
        int sourceTable = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'logical_filesystem_event_sources';");
        int readinessColumn = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM pragma_table_info('logical_filesystem_events') WHERE name = 'readiness_observed_length';");

        Assert.Equal(4, version);
        Assert.Equal(1, sourceTable);
        Assert.Equal(1, readinessColumn);
    }

    [Fact]
    public async Task MigrateAsyncAppliesConfigurationPackageSchema()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);

        await migrator.MigrateAsync(CancellationToken.None);
        await migrator.MigrateAsync(CancellationToken.None);

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();

        int version = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 8;");
        int tableCount = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'configuration_packages';");
        int credentialKindColumn = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM pragma_table_info('local_credentials') WHERE name = 'credential_kind';");
        int schemaEleven = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 11;");
        int attemptTokenColumn = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM pragma_table_info('action_executions') WHERE name = 'attempt_token';");
        int retentionStateTable = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'retention_state';");
        int schemaTwelve = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 12;");
        int definitionSnapshotColumn = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM pragma_table_info('workflow_executions') WHERE name = 'definition_snapshot_json';");
        int schemaThirteen = await ReadSingleIntAsync(
            connection,
            "SELECT version FROM schema_migrations WHERE version = 13;");
        int networkSettingsTable = await ReadSingleIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'local_network_settings';");

        Assert.Equal(8, version);
        Assert.Equal(1, tableCount);
        Assert.Equal(1, credentialKindColumn);
        Assert.Equal(11, schemaEleven);
        Assert.Equal(1, attemptTokenColumn);
        Assert.Equal(1, retentionStateTable);
        Assert.Equal(12, schemaTwelve);
        Assert.Equal(1, definitionSnapshotColumn);
        Assert.Equal(13, schemaThirteen);
        Assert.Equal(1, networkSettingsTable);
        Assert.Equal(13, SqliteLocalDatabaseMigrator.LatestSchemaVersion);
    }

    [Fact]
    public async Task MigrateAsyncFailsWhenDatabaseHasFutureSchemaVersion()
    {
        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE schema_migrations (
                version INTEGER PRIMARY KEY,
                applied_at_utc TEXT NOT NULL
            );

            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES (99, '2026-08-25T16:00:00.0000000+00:00');
            """;
        await command.ExecuteNonQueryAsync();

        SqliteLocalDatabaseMigrator migrator = new(_databasePath);

        LocalDatabaseMigrationException exception = await Assert.ThrowsAsync<LocalDatabaseMigrationException>(
            () => migrator.MigrateAsync(CancellationToken.None));

        Assert.Contains("newer than supported", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MigrateAsyncFailsClearlyWhenDatabaseIsLocked()
    {
        await using SqliteConnection lockingConnection = new($"Data Source={_databasePath}");
        await lockingConnection.OpenAsync();

        await using SqliteCommand lockCommand = lockingConnection.CreateCommand();
        lockCommand.CommandText =
            """
            BEGIN EXCLUSIVE;

            CREATE TABLE lock_holder (
                id INTEGER PRIMARY KEY
            );
            """;
        await lockCommand.ExecuteNonQueryAsync();

        SqliteLocalDatabaseMigrator blockedMigrator = new(_databasePath);

        LocalDatabaseMigrationException exception = await Assert.ThrowsAsync<LocalDatabaseMigrationException>(
            () => blockedMigrator.MigrateAsync(CancellationToken.None));

        Assert.IsType<SqliteException>(exception.InnerException);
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

    private static async Task<int> ReadSingleIntAsync(
        SqliteConnection connection,
        string commandText)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = commandText;

        object? result = await command.ExecuteScalarAsync();

        return Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture);
    }
}
