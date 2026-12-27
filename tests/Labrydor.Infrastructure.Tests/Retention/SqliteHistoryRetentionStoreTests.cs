using Labrydor.Application.Retention;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Retention;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Retention;

public sealed class SqliteHistoryRetentionStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);
    private readonly string _databasePath;

    public SqliteHistoryRetentionStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task PrunesTerminalChainAndOldAuditButPreservesInFlightChain()
    {
        await new SqliteLocalDatabaseMigrator(_databasePath).MigrateAsync(CancellationToken.None);
        await SeedChainAsync("terminal", workflowStatus: 3, actionStatus: 3);
        await SeedChainAsync("active", workflowStatus: 2, actionStatus: 2);
        await SeedAuditAsync("old-audit", Now.AddDays(-400));
        await SeedAuditAsync("recent-audit", Now.AddDays(-10));

        DataRetentionOptions options = Options();
        SqliteHistoryRetentionStore store = new(_databasePath);

        RetentionBatchResult result = await store.PruneBatchAsync(Now, options, CancellationToken.None);
        RetentionSnapshot snapshot = await store.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(1, result.RawEventsDeleted);
        Assert.Equal(1, result.LogicalEventsDeleted);
        Assert.Equal(1, result.WorkflowExecutionsDeleted);
        Assert.Equal(1, result.ActionExecutionsDeleted);
        Assert.Equal(1, result.AuditEventsDeleted);
        Assert.Equal(1, snapshot.RawEventCount);
        Assert.Equal(1, snapshot.LogicalEventCount);
        Assert.Equal(1, snapshot.WorkflowExecutionCount);
        Assert.Equal(1, snapshot.ActionExecutionCount);
        Assert.Equal(1, snapshot.AuditEventCount);
    }

    [Fact]
    public async Task RowCapDeletesOnlyOneBoundedBatch()
    {
        await new SqliteLocalDatabaseMigrator(_databasePath).MigrateAsync(CancellationToken.None);
        await SeedRawAsync("raw-1", Now.AddMinutes(-3));
        await SeedRawAsync("raw-2", Now.AddMinutes(-2));
        await SeedRawAsync("raw-3", Now.AddMinutes(-1));

        DataRetentionOptions options = Options();
        options.RawEventDays = 30;
        options.RawEventMaxRows = 1;
        options.BatchSize = 1;
        SqliteHistoryRetentionStore store = new(_databasePath);

        RetentionBatchResult first = await store.PruneBatchAsync(Now, options, CancellationToken.None);
        RetentionSnapshot afterFirst = await store.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(1, first.RawEventsDeleted);
        Assert.Equal(2, afterFirst.RawEventCount);
    }

    [Fact]
    public async Task AuditPolicyChangesAreDurableAndMaintenanceEnablesIncrementalVacuum()
    {
        await new SqliteLocalDatabaseMigrator(_databasePath).MigrateAsync(CancellationToken.None);
        SqliteHistoryRetentionStore store = new(_databasePath);

        int? previous = await store.UpdateAuditRetentionDaysAsync(180, CancellationToken.None);
        bool vacuumed = await store.MaintainStorageAsync(Now, 100, CancellationToken.None);
        RetentionSnapshot snapshot = await store.GetSnapshotAsync(CancellationToken.None);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA auto_vacuum;";
        long autoVacuum = Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(DataRetentionOptions.DefaultAuditDays, previous);
        Assert.True(vacuumed);
        Assert.Equal(2, autoVacuum);
        Assert.Equal(Now, snapshot.LastRunAtUtc);
        Assert.Equal(Now, snapshot.LastVacuumAtUtc);
    }

    private async Task SeedChainAsync(string prefix, int workflowStatus, int actionStatus)
    {
        string rawId = $"{prefix}-raw";
        string logicalId = $"{prefix}-logical";
        string workflowId = $"{prefix}-workflow";
        DateTimeOffset old = Now.AddDays(-40);
        await ExecuteAsync(
            """
            INSERT INTO filesystem_events
                (id, watch_id, kind, path, observed_at_utc, recorded_at_utc, status, attempts)
            VALUES ($rawId, 'watch', 1, $path, $old, $old, 3, 1);

            INSERT INTO logical_filesystem_events
                (id, raw_event_id, watch_id, kind, path, observed_at_utc, ready_at_utc, status, correlation_key)
            VALUES ($logicalId, $rawId, 'watch', 1, $path, $old, $old, 5, $logicalId);

            INSERT INTO logical_filesystem_event_sources (logical_event_id, raw_event_id, recorded_at_utc)
            VALUES ($logicalId, $rawId, $old);

            INSERT INTO workflow_executions
                (id, workflow_id, watch_id, logical_event_id, status, created_at_utc, updated_at_utc, retry_count)
            VALUES ($workflowId, 'workflow', 'watch', $logicalId, $workflowStatus, $old, $old, 0);

            INSERT INTO action_executions
                (id, workflow_execution_id, action_id, status, created_at_utc, updated_at_utc, attempt)
            VALUES ($actionId, $workflowId, 'action', $actionStatus, $old, $old, 1);
            """,
            ("$rawId", rawId),
            ("$logicalId", logicalId),
            ("$workflowId", workflowId),
            ("$actionId", $"{prefix}-action"),
            ("$path", $@"C:\watch\{prefix}.txt"),
            ("$old", old.ToString("O")),
            ("$workflowStatus", workflowStatus),
            ("$actionStatus", actionStatus));
    }

    private Task SeedRawAsync(string id, DateTimeOffset observedAtUtc)
        => ExecuteAsync(
            """
            INSERT INTO filesystem_events
                (id, watch_id, kind, path, observed_at_utc, recorded_at_utc, status, attempts)
            VALUES ($id, 'watch', 1, $id, $observedAtUtc, $observedAtUtc, 3, 1);
            """,
            ("$id", id),
            ("$observedAtUtc", observedAtUtc.ToString("O")));

    private Task SeedAuditAsync(string id, DateTimeOffset recordedAtUtc)
        => ExecuteAsync(
            """
            INSERT INTO audit_events
                (id, actor, action, target, recorded_at_utc, source)
            VALUES ($id, 'test', 'test', 'test', $recordedAtUtc, 'test');
            """,
            ("$id", id),
            ("$recordedAtUtc", recordedAtUtc.ToString("O")));

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static DataRetentionOptions Options()
        => new()
        {
            RawEventDays = 30,
            RawEventMaxRows = 0,
            LogicalEventDays = 30,
            LogicalEventMaxRows = 0,
            WorkflowExecutionDays = 30,
            WorkflowExecutionMaxRows = 0,
            ActionExecutionDays = 30,
            ActionExecutionMaxRows = 0,
            AuditDays = 365,
            AuditMaxRows = 0,
            BatchSize = 10
        };

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
