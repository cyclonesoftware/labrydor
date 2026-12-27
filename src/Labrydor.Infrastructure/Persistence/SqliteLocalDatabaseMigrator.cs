using Labrydor.Application.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

public sealed class SqliteLocalDatabaseMigrator : ILocalDatabaseMigrator
{
    public const int LatestSchemaVersion = 13;

    private readonly string _databasePath;

    public SqliteLocalDatabaseMigrator(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        EnsureDirectoryExists();
        AgentDatabaseEncryption.Prepare(_databasePath);

        try
        {
            await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await ExecuteNonQueryAsync(
                connection,
                """
                PRAGMA journal_mode = WAL;
                """,
                cancellationToken).ConfigureAwait(false);

            await EnsureSchemaVersionTableAsync(connection, cancellationToken).ConfigureAwait(false);

            IReadOnlySet<int> appliedVersions = await GetAppliedVersionsAsync(connection, cancellationToken)
                .ConfigureAwait(false);

            int currentVersion = appliedVersions.Count == 0 ? 0 : appliedVersions.Max();

            if (currentVersion > LatestSchemaVersion)
            {
                throw new LocalDatabaseMigrationException(
                    $"Local database schema version {currentVersion} is newer than supported version {LatestSchemaVersion}.");
            }

            if (!appliedVersions.Contains(1))
            {
                await ApplyMigration0001Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(2))
            {
                await ApplyMigration0002Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(3))
            {
                await ApplyMigration0003Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(4))
            {
                await ApplyMigration0004Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(5))
            {
                await ApplyMigration0005Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(6))
            {
                await ApplyMigration0006Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(7))
            {
                await ApplyMigration0007Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(8))
            {
                await ApplyMigration0008Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(9))
            {
                await ApplyMigration0009Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(10))
            {
                await ApplyMigration0010Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(11))
            {
                await ApplyMigration0011Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(12))
            {
                await ApplyMigration0012Async(connection, cancellationToken).ConfigureAwait(false);
            }

            if (!appliedVersions.Contains(13))
            {
                await ApplyMigration0013Async(connection, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (SqliteException exception)
        {
            throw new LocalDatabaseMigrationException(
                $"Local database migration failed for '{_databasePath}'.",
                exception);
        }
    }

    private void EnsureDirectoryExists()
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(_databasePath));

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static async Task EnsureSchemaVersionTableAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await ExecuteNonQueryAsync(
            connection,
            """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                applied_at_utc TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlySet<int>> GetAppliedVersionsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT version
            FROM schema_migrations;
            """;

        HashSet<int> versions = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            versions.Add(reader.GetInt32(0));
        }

        return versions;
    }

    private static async Task ApplyMigration0001Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS filesystem_events (
                sequence INTEGER PRIMARY KEY AUTOINCREMENT,
                id TEXT NOT NULL UNIQUE,
                watch_id TEXT NOT NULL,
                kind INTEGER NOT NULL,
                path TEXT NOT NULL,
                previous_path TEXT NULL,
                observed_at_utc TEXT NOT NULL,
                recorded_at_utc TEXT NOT NULL,
                status INTEGER NOT NULL,
                attempts INTEGER NOT NULL DEFAULT 0,
                last_error TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_filesystem_events_status_sequence
            ON filesystem_events(status, sequence);

            CREATE TABLE IF NOT EXISTS logical_filesystem_events (
                sequence INTEGER PRIMARY KEY AUTOINCREMENT,
                id TEXT NOT NULL UNIQUE,
                raw_event_id TEXT NULL,
                watch_id TEXT NOT NULL,
                kind INTEGER NOT NULL,
                path TEXT NOT NULL,
                previous_path TEXT NULL,
                observed_at_utc TEXT NOT NULL,
                ready_at_utc TEXT NOT NULL,
                status INTEGER NOT NULL,
                correlation_key TEXT NULL,
                FOREIGN KEY (raw_event_id) REFERENCES filesystem_events(id)
            );

            CREATE INDEX IF NOT EXISTS ix_logical_filesystem_events_status_sequence
            ON logical_filesystem_events(status, sequence);

            CREATE TABLE IF NOT EXISTS workflow_executions (
                id TEXT PRIMARY KEY,
                workflow_id TEXT NOT NULL,
                watch_id TEXT NOT NULL,
                logical_event_id TEXT NOT NULL,
                status INTEGER NOT NULL,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                started_at_utc TEXT NULL,
                completed_at_utc TEXT NULL,
                retry_count INTEGER NOT NULL DEFAULT 0,
                next_retry_at_utc TEXT NULL,
                last_error TEXT NULL,
                FOREIGN KEY (logical_event_id) REFERENCES logical_filesystem_events(id)
            );

            CREATE INDEX IF NOT EXISTS ix_workflow_executions_status_updated
            ON workflow_executions(status, updated_at_utc);

            CREATE TABLE IF NOT EXISTS action_executions (
                id TEXT PRIMARY KEY,
                workflow_execution_id TEXT NOT NULL,
                action_id TEXT NOT NULL,
                status INTEGER NOT NULL,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                started_at_utc TEXT NULL,
                completed_at_utc TEXT NULL,
                attempt INTEGER NOT NULL DEFAULT 0,
                next_retry_at_utc TEXT NULL,
                result_code TEXT NULL,
                error TEXT NULL,
                FOREIGN KEY (workflow_execution_id) REFERENCES workflow_executions(id)
            );

            CREATE INDEX IF NOT EXISTS ix_action_executions_workflow_execution
            ON action_executions(workflow_execution_id);

            CREATE TABLE IF NOT EXISTS monitoring_checkpoints (
                watch_id TEXT NOT NULL,
                provider TEXT NOT NULL,
                checkpoint_kind TEXT NOT NULL,
                checkpoint_value TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                PRIMARY KEY (watch_id, provider, checkpoint_kind)
            );

            CREATE TABLE IF NOT EXISTS local_configuration_state (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                active_version INTEGER NOT NULL,
                activated_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS audit_events (
                sequence INTEGER PRIMARY KEY AUTOINCREMENT,
                id TEXT NOT NULL UNIQUE,
                actor TEXT NOT NULL,
                action TEXT NOT NULL,
                target TEXT NOT NULL,
                previous_value TEXT NULL,
                new_value TEXT NULL,
                recorded_at_utc TEXT NOT NULL,
                source TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_audit_events_sequence
            ON audit_events(sequence);

            CREATE TABLE IF NOT EXISTS outbound_export_state (
                stream_name TEXT PRIMARY KEY,
                cursor_value TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL,
                last_error TEXT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 1);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0002Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS monitoring_snapshots (
                watch_id TEXT NOT NULL,
                provider TEXT NOT NULL,
                format_version INTEGER NOT NULL,
                captured_at_utc TEXT NOT NULL,
                entries_json TEXT NOT NULL,
                PRIMARY KEY (watch_id, provider)
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 2);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0003Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS watch_reconciliation_state (
                watch_id TEXT PRIMARY KEY,
                status INTEGER NOT NULL,
                reason TEXT NULL,
                provider TEXT NULL,
                requested_at_utc TEXT NOT NULL,
                started_at_utc TEXT NULL,
                completed_at_utc TEXT NULL,
                attempts INTEGER NOT NULL DEFAULT 0,
                last_error TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_watch_reconciliation_state_status
            ON watch_reconciliation_state(status);

            CREATE TABLE IF NOT EXISTS reconciliation_inventory (
                watch_id TEXT PRIMARY KEY,
                format_version INTEGER NOT NULL,
                captured_at_utc TEXT NOT NULL,
                entries_json TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 3);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0004Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            ALTER TABLE logical_filesystem_events
            ADD COLUMN correlation_id TEXT NULL;

            ALTER TABLE logical_filesystem_events
            ADD COLUMN readiness_checked_at_utc TEXT NULL;

            ALTER TABLE logical_filesystem_events
            ADD COLUMN readiness_observed_length INTEGER NULL;

            ALTER TABLE logical_filesystem_events
            ADD COLUMN readiness_observed_last_write_utc TEXT NULL;

            ALTER TABLE logical_filesystem_events
            ADD COLUMN readiness_attempts INTEGER NOT NULL DEFAULT 0;

            ALTER TABLE logical_filesystem_events
            ADD COLUMN readiness_last_error TEXT NULL;

            CREATE INDEX IF NOT EXISTS ix_logical_filesystem_events_correlation
            ON logical_filesystem_events(watch_id, correlation_key, status, sequence);

            CREATE TABLE IF NOT EXISTS logical_filesystem_event_sources (
                logical_event_id TEXT NOT NULL,
                raw_event_id TEXT NOT NULL,
                recorded_at_utc TEXT NOT NULL,
                PRIMARY KEY (logical_event_id, raw_event_id),
                FOREIGN KEY (logical_event_id) REFERENCES logical_filesystem_events(id),
                FOREIGN KEY (raw_event_id) REFERENCES filesystem_events(id)
            );

            CREATE INDEX IF NOT EXISTS ix_logical_filesystem_event_sources_raw
            ON logical_filesystem_event_sources(raw_event_id);
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 4);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0005Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS local_secrets (
                name TEXT PRIMARY KEY,
                protected_value BLOB NOT NULL,
                updated_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS local_credentials (
                name TEXT PRIMARY KEY,
                role INTEGER NOT NULL,
                token_hash TEXT NOT NULL,
                salt TEXT NOT NULL,
                created_at_utc TEXT NOT NULL,
                credential_kind INTEGER NOT NULL DEFAULT 1
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 5);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0008Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        if (!await ColumnExistsAsync(connection, transaction, "local_credentials", "credential_kind", cancellationToken).ConfigureAwait(false))
        {
            await ExecuteNonQueryAsync(
                connection,
                transaction,
                """
                ALTER TABLE local_credentials
                ADD COLUMN credential_kind INTEGER NOT NULL DEFAULT 1;
                """,
                cancellationToken).ConfigureAwait(false);
        }

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE INDEX IF NOT EXISTS ix_filesystem_events_history
            ON filesystem_events(watch_id, status, observed_at_utc, sequence);

            CREATE INDEX IF NOT EXISTS ix_logical_filesystem_events_history
            ON logical_filesystem_events(watch_id, status, observed_at_utc, sequence);

            CREATE INDEX IF NOT EXISTS ix_workflow_executions_history
            ON workflow_executions(watch_id, status, updated_at_utc);
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 8);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0009Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        // Console passwords and API tokens may share a name (both bootstrap as "admin"). Unique-on-name
        // caused SetConsolePasswordAsync to replace the API token. Key is (name, kind).
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE local_credentials_v9 (
                name TEXT NOT NULL,
                role INTEGER NOT NULL,
                token_hash TEXT NOT NULL,
                salt TEXT NOT NULL,
                created_at_utc TEXT NOT NULL,
                credential_kind INTEGER NOT NULL,
                PRIMARY KEY (name, credential_kind)
            );

            INSERT INTO local_credentials_v9 (name, role, token_hash, salt, created_at_utc, credential_kind)
            SELECT name, role, token_hash, salt, created_at_utc, credential_kind
            FROM local_credentials;

            DROP TABLE local_credentials;
            ALTER TABLE local_credentials_v9 RENAME TO local_credentials;
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 9);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0010Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            ALTER TABLE action_executions
            ADD COLUMN attempt_token TEXT NULL;

            ALTER TABLE action_executions
            ADD COLUMN effect_started_at_utc TEXT NULL;

            UPDATE action_executions
            SET attempt_token = lower(hex(randomblob(16)))
            WHERE attempt > 0 AND attempt_token IS NULL;

            CREATE INDEX IF NOT EXISTS ix_action_executions_status_updated
            ON action_executions(status, updated_at_utc);
            """,
            cancellationToken).ConfigureAwait(false);

        await RecordMigrationAsync(connection, transaction, 10, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0011Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS retention_state (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                last_run_at_utc TEXT NULL,
                last_vacuum_at_utc TEXT NULL,
                audit_retention_days INTEGER NOT NULL
            );

            INSERT OR IGNORE INTO retention_state (id, audit_retention_days)
            VALUES (1, 365);

            CREATE INDEX IF NOT EXISTS ix_filesystem_events_retention
            ON filesystem_events(status, observed_at_utc, sequence);

            CREATE INDEX IF NOT EXISTS ix_logical_filesystem_events_retention
            ON logical_filesystem_events(status, observed_at_utc, sequence);

            CREATE INDEX IF NOT EXISTS ix_workflow_executions_retention
            ON workflow_executions(status, updated_at_utc, id);

            CREATE INDEX IF NOT EXISTS ix_action_executions_retention
            ON action_executions(status, updated_at_utc, id);

            CREATE INDEX IF NOT EXISTS ix_audit_events_retention
            ON audit_events(recorded_at_utc, sequence);
            """,
            cancellationToken).ConfigureAwait(false);

        await RecordMigrationAsync(connection, transaction, 11, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0012Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            ALTER TABLE workflow_executions
            ADD COLUMN definition_snapshot_json TEXT NULL;
            """,
            cancellationToken).ConfigureAwait(false);

        await RecordMigrationAsync(connection, transaction, 12, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0013Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS local_network_settings (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                bind_ui_external INTEGER NOT NULL DEFAULT 0,
                bind_api_external INTEGER NOT NULL DEFAULT 0,
                listen_port INTEGER NOT NULL DEFAULT 5075,
                updated_at_utc TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await RecordMigrationAsync(connection, transaction, 13, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task RecordMigrationAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int version,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", version);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> ColumnExistsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableName,
        string columnName,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA table_info({tableName});";

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task ApplyMigration0006Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS watch_control (
                watch_id TEXT PRIMARY KEY,
                paused INTEGER NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 6);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyMigration0007Async(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await ExecuteNonQueryAsync(
            connection,
            transaction,
            """
            CREATE TABLE IF NOT EXISTS configuration_packages (
                slot TEXT PRIMARY KEY CHECK (slot IN ('active', 'staged')),
                format_version INTEGER NOT NULL,
                package_json TEXT NOT NULL,
                recorded_at_utc TEXT NOT NULL,
                previous_version INTEGER NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText =
            """
            INSERT INTO schema_migrations (version, applied_at_utc)
            VALUES ($version, $appliedAtUtc);
            """;
        versionCommand.Parameters.AddWithValue("$version", 7);
        versionCommand.Parameters.AddWithValue("$appliedAtUtc", SqliteLocalDatabase.FormatDateTime(DateTimeOffset.UtcNow));
        await versionCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        string commandText,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string commandText,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
