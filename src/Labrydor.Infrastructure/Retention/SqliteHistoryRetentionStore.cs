using Labrydor.Application.Events;
using Labrydor.Application.Retention;
using Labrydor.Application.Workflows;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Retention;

public sealed class SqliteHistoryRetentionStore : IHistoryRetentionStore
{
    private readonly string _databasePath;

    public SqliteHistoryRetentionStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task<RetentionBatchResult> PruneBatchAsync(
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteTransaction transaction = connection.BeginTransaction();

        IReadOnlyList<string> actionIds = await SelectActionIdsAsync(connection, transaction, nowUtc, options, cancellationToken)
            .ConfigureAwait(false);
        int actionDeleted = await DeleteByIdsAsync(connection, transaction, "action_executions", "id", actionIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<string> workflowIds = await SelectWorkflowIdsAsync(connection, transaction, nowUtc, options, cancellationToken)
            .ConfigureAwait(false);
        actionDeleted += await DeleteByIdsAsync(
            connection,
            transaction,
            "action_executions",
            "workflow_execution_id",
            workflowIds,
            cancellationToken).ConfigureAwait(false);
        int workflowsDeleted = await DeleteByIdsAsync(connection, transaction, "workflow_executions", "id", workflowIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<string> logicalIds = await SelectLogicalIdsAsync(connection, transaction, nowUtc, options, cancellationToken)
            .ConfigureAwait(false);
        await DeleteByIdsAsync(
            connection,
            transaction,
            "logical_filesystem_event_sources",
            "logical_event_id",
            logicalIds,
            cancellationToken).ConfigureAwait(false);
        int logicalDeleted = await DeleteByIdsAsync(connection, transaction, "logical_filesystem_events", "id", logicalIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<string> rawIds = await SelectRawIdsAsync(connection, transaction, nowUtc, options, cancellationToken)
            .ConfigureAwait(false);
        int rawDeleted = await DeleteByIdsAsync(connection, transaction, "filesystem_events", "id", rawIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<long> auditSequences = await SelectAuditSequencesAsync(connection, transaction, nowUtc, options, cancellationToken)
            .ConfigureAwait(false);
        int auditDeleted = await DeleteBySequencesAsync(connection, transaction, auditSequences, cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new RetentionBatchResult(rawDeleted, logicalDeleted, workflowsDeleted, actionDeleted, auditDeleted);
    }

    public async Task<RetentionSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        (long rawCount, DateTimeOffset? rawOldest) = await ReadCountAndOldestAsync(
            connection,
            "filesystem_events",
            "observed_at_utc",
            "status IN (3, 4)",
            cancellationToken).ConfigureAwait(false);
        (long logicalCount, DateTimeOffset? logicalOldest) = await ReadCountAndOldestAsync(
            connection,
            "logical_filesystem_events",
            "observed_at_utc",
            "status IN (3, 4, 5, 6)",
            cancellationToken).ConfigureAwait(false);
        (long workflowCount, DateTimeOffset? workflowOldest) = await ReadCountAndOldestAsync(
            connection,
            "workflow_executions",
            "updated_at_utc",
            "status IN (3, 4, 5)",
            cancellationToken).ConfigureAwait(false);
        (long actionCount, DateTimeOffset? actionOldest) = await ReadCountAndOldestAsync(
            connection,
            "action_executions",
            "updated_at_utc",
            "status IN (3, 4, 5)",
            cancellationToken).ConfigureAwait(false);
        (long auditCount, DateTimeOffset? auditOldest) = await ReadCountAndOldestAsync(
            connection,
            "audit_events",
            "recorded_at_utc",
            "1 = 1",
            cancellationToken).ConfigureAwait(false);

        (DateTimeOffset? lastRun, DateTimeOffset? lastVacuum) = await ReadMaintenanceStateAsync(connection, cancellationToken)
            .ConfigureAwait(false);
        long databaseBytes = File.Exists(_databasePath) ? new FileInfo(_databasePath).Length : 0;
        string walPath = $"{_databasePath}-wal";
        long walBytes = File.Exists(walPath) ? new FileInfo(walPath).Length : 0;

        return new RetentionSnapshot(
            rawCount,
            rawOldest,
            logicalCount,
            logicalOldest,
            workflowCount,
            workflowOldest,
            actionCount,
            actionOldest,
            auditCount,
            auditOldest,
            databaseBytes,
            walBytes,
            lastRun,
            lastVacuum);
    }

    public async Task<int?> UpdateAuditRetentionDaysAsync(
        int auditRetentionDays,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteTransaction transaction = connection.BeginTransaction();

        await using SqliteCommand read = connection.CreateCommand();
        read.Transaction = transaction;
        read.CommandText = "SELECT audit_retention_days FROM retention_state WHERE id = 1;";
        object? value = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        int? previous = value is null or DBNull ? null : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);

        await using SqliteCommand update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText =
            """
            INSERT INTO retention_state (id, audit_retention_days)
            VALUES (1, $days)
            ON CONFLICT(id) DO UPDATE SET audit_retention_days = excluded.audit_retention_days;
            """;
        update.Parameters.AddWithValue("$days", auditRetentionDays);
        await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return previous;
    }

    public async Task<bool> MaintainStorageAsync(
        DateTimeOffset maintainedAtUtc,
        int incrementalVacuumPages,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await UpdateMaintenanceTimestampAsync(connection, "last_run_at_utc", maintainedAtUtc, cancellationToken)
            .ConfigureAwait(false);
        await ExecuteNonQueryAsync(connection, "PRAGMA wal_checkpoint(PASSIVE);", cancellationToken).ConfigureAwait(false);

        if (incrementalVacuumPages <= 0 || await HasInFlightWorkflowsAsync(connection, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        long autoVacuumMode = Convert.ToInt64(
            await ExecuteScalarAsync(connection, "PRAGMA auto_vacuum;", cancellationToken).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);
        if (autoVacuumMode != 2)
        {
            await ExecuteNonQueryAsync(connection, "PRAGMA auto_vacuum = INCREMENTAL;", cancellationToken).ConfigureAwait(false);
            await ExecuteNonQueryAsync(connection, "VACUUM;", cancellationToken).ConfigureAwait(false);
        }

        await ExecuteNonQueryAsync(
            connection,
            $"PRAGMA incremental_vacuum({incrementalVacuumPages});",
            cancellationToken).ConfigureAwait(false);
        await ExecuteNonQueryAsync(connection, "PRAGMA wal_checkpoint(TRUNCATE);", cancellationToken).ConfigureAwait(false);
        await UpdateMaintenanceTimestampAsync(connection, "last_vacuum_at_utc", maintainedAtUtc, cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    private static Task<IReadOnlyList<string>> SelectActionIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
        => SelectTextIdsAsync(
            connection,
            transaction,
            "action_executions ae JOIN workflow_executions we ON we.id = ae.workflow_execution_id",
            "ae.id",
            "ae.updated_at_utc",
            "ae.status IN (3, 4, 5) AND we.status IN (3, 4, 5)",
            nowUtc.AddDays(-options.ActionExecutionDays),
            options.ActionExecutionMaxRows,
            options.BatchSize,
            cancellationToken);

    private static Task<IReadOnlyList<string>> SelectWorkflowIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
        => SelectTextIdsAsync(
            connection,
            transaction,
            "workflow_executions we",
            "we.id",
            "we.updated_at_utc",
            "we.status IN (3, 4, 5)",
            nowUtc.AddDays(-options.WorkflowExecutionDays),
            options.WorkflowExecutionMaxRows,
            options.BatchSize,
            cancellationToken);

    private static Task<IReadOnlyList<string>> SelectLogicalIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
        => SelectTextIdsAsync(
            connection,
            transaction,
            "logical_filesystem_events le",
            "le.id",
            "le.observed_at_utc",
            "le.status IN (3, 4, 5, 6) AND NOT EXISTS (SELECT 1 FROM workflow_executions we WHERE we.logical_event_id = le.id) " +
            "AND NOT EXISTS (SELECT 1 FROM filesystem_events fe WHERE fe.status IN (1, 2) AND " +
            "(fe.id = le.raw_event_id OR EXISTS (SELECT 1 FROM logical_filesystem_event_sources les " +
            "WHERE les.logical_event_id = le.id AND les.raw_event_id = fe.id)))",
            nowUtc.AddDays(-options.LogicalEventDays),
            options.LogicalEventMaxRows,
            options.BatchSize,
            cancellationToken);

    private static Task<IReadOnlyList<string>> SelectRawIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
        => SelectTextIdsAsync(
            connection,
            transaction,
            "filesystem_events fe",
            "fe.id",
            "fe.observed_at_utc",
            "fe.status IN (3, 4) AND NOT EXISTS (SELECT 1 FROM logical_filesystem_events le WHERE le.raw_event_id = fe.id) AND NOT EXISTS (SELECT 1 FROM logical_filesystem_event_sources les WHERE les.raw_event_id = fe.id)",
            nowUtc.AddDays(-options.RawEventDays),
            options.RawEventMaxRows,
            options.BatchSize,
            cancellationToken);

    private static async Task<IReadOnlyList<string>> SelectTextIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string fromClause,
        string idExpression,
        string timestampExpression,
        string eligibleCondition,
        DateTimeOffset cutoffUtc,
        int maximumRows,
        int batchSize,
        CancellationToken cancellationToken)
    {
        string capSelection = maximumRows > 0
            ? $"UNION SELECT id FROM (SELECT {idExpression} AS id, {timestampExpression} AS stamp FROM {fromClause} WHERE {eligibleCondition} ORDER BY stamp DESC, id DESC LIMIT -1 OFFSET $maximumRows)"
            : string.Empty;

        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
            WITH candidates AS (
                SELECT {idExpression} AS id
                FROM {fromClause}
                WHERE {eligibleCondition} AND {timestampExpression} < $cutoffUtc
                {capSelection}
            )
            SELECT id
            FROM candidates
            LIMIT $batchSize;
            """;
        command.Parameters.AddWithValue("$cutoffUtc", SqliteLocalDatabase.FormatDateTime(cutoffUtc));
        command.Parameters.AddWithValue("$batchSize", batchSize);
        if (maximumRows > 0)
        {
            command.Parameters.AddWithValue("$maximumRows", maximumRows);
        }

        List<string> ids = new();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private static async Task<IReadOnlyList<long>> SelectAuditSequencesAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken)
    {
        string capSelection = options.AuditMaxRows > 0
            ? "UNION SELECT sequence FROM (SELECT sequence, recorded_at_utc FROM audit_events ORDER BY recorded_at_utc DESC, sequence DESC LIMIT -1 OFFSET $maximumRows)"
            : string.Empty;
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
            WITH candidates AS (
                SELECT sequence FROM audit_events WHERE recorded_at_utc < $cutoffUtc
                {capSelection}
            )
            SELECT sequence FROM candidates LIMIT $batchSize;
            """;
        command.Parameters.AddWithValue("$cutoffUtc", SqliteLocalDatabase.FormatDateTime(nowUtc.AddDays(-options.AuditDays)));
        command.Parameters.AddWithValue("$batchSize", options.BatchSize);
        if (options.AuditMaxRows > 0)
        {
            command.Parameters.AddWithValue("$maximumRows", options.AuditMaxRows);
        }

        List<long> sequences = new();
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sequences.Add(reader.GetInt64(0));
        }

        return sequences;
    }

    private static async Task<int> DeleteByIdsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        string column,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return 0;
        }

        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"DELETE FROM {table} WHERE {column} IN ({AddParameters(command, ids)});";
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> DeleteBySequencesAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<long> sequences,
        CancellationToken cancellationToken)
    {
        if (sequences.Count == 0)
        {
            return 0;
        }

        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        List<string> names = new(sequences.Count);
        for (int index = 0; index < sequences.Count; index++)
        {
            string name = $"$id{index}";
            names.Add(name);
            command.Parameters.AddWithValue(name, sequences[index]);
        }

        command.CommandText = $"DELETE FROM audit_events WHERE sequence IN ({string.Join(", ", names)});";
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string AddParameters(SqliteCommand command, IReadOnlyList<string> ids)
    {
        List<string> names = new(ids.Count);
        for (int index = 0; index < ids.Count; index++)
        {
            string name = $"$id{index}";
            names.Add(name);
            command.Parameters.AddWithValue(name, ids[index]);
        }

        return string.Join(", ", names);
    }

    private static async Task<(long Count, DateTimeOffset? Oldest)> ReadCountAndOldestAsync(
        SqliteConnection connection,
        string table,
        string timestampColumn,
        string terminalCondition,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*), MIN(CASE WHEN {terminalCondition} THEN {timestampColumn} END) FROM {table};";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        return (
            reader.GetInt64(0),
            reader.IsDBNull(1) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(1)));
    }

    private static async Task<(DateTimeOffset? LastRun, DateTimeOffset? LastVacuum)> ReadMaintenanceStateAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT last_run_at_utc, last_vacuum_at_utc FROM retention_state WHERE id = 1;";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return (null, null);
        }

        return (
            reader.IsDBNull(0) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(0)),
            reader.IsDBNull(1) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(1)));
    }

    private static async Task<bool> HasInFlightWorkflowsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        object? count = await ExecuteScalarAsync(
            connection,
            "SELECT COUNT(*) FROM workflow_executions WHERE status NOT IN (3, 4, 5);",
            cancellationToken).ConfigureAwait(false);
        return Convert.ToInt64(count, System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    private static async Task UpdateMaintenanceTimestampAsync(
        SqliteConnection connection,
        string column,
        DateTimeOffset timestamp,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"UPDATE retention_state SET {column} = $timestamp WHERE id = 1;";
        command.Parameters.AddWithValue("$timestamp", SqliteLocalDatabase.FormatDateTime(timestamp));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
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

    private static async Task<object> ExecuteScalarAsync(
        SqliteConnection connection,
        string commandText,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = commandText;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"SQLite command returned no value: {commandText}");
    }
}
