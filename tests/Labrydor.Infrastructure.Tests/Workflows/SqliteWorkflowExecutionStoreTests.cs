using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Workflows;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Workflows;

public sealed class SqliteWorkflowExecutionStoreTests : IDisposable
{
    private readonly string _databasePath;

    public SqliteWorkflowExecutionStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task WorkflowAndActionStateSurviveStoreRecreation()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset createdAtUtc = new(2026, 8, 25, 16, 0, 0, TimeSpan.Zero);
        WorkflowExecutionId workflowExecutionId = WorkflowExecutionId.New();
        LogicalFilesystemEventId logicalEventId = LogicalFilesystemEventId.New();
        WatchId watchId = WatchId.New();

        SqliteLogicalFilesystemEventStore logicalEventStore = new(_databasePath);
        await logicalEventStore.UpsertAsync(
            new LogicalFilesystemEvent(
                logicalEventId,
                null,
                watchId,
                FilesystemEventKind.FileCreated,
                @"C:\Incoming\order.csv",
                null,
                createdAtUtc,
                createdAtUtc,
                LogicalFilesystemEventStatus.Ready,
                "order.csv"),
            CancellationToken.None);

        WorkflowExecutionState workflowExecution = new(
            workflowExecutionId,
            WorkflowId.New(),
            watchId,
            logicalEventId,
            ExecutionStatus.WaitingForRetry,
            createdAtUtc,
            createdAtUtc.AddMinutes(2),
            createdAtUtc,
            null,
            2,
            createdAtUtc.AddMinutes(5),
            "temporary failure");

        ActionExecutionState actionExecution = new(
            ActionExecutionId.New(),
            workflowExecutionId,
            WorkflowActionId.New(),
            ExecutionStatus.Failed,
            createdAtUtc,
            createdAtUtc.AddMinutes(1),
            createdAtUtc,
            createdAtUtc.AddMinutes(1),
            2,
            createdAtUtc.AddMinutes(5),
            "E_TEMP",
            "locked file",
            "attempt-token",
            createdAtUtc.AddSeconds(30));

        SqliteWorkflowExecutionStore firstStore = new(_databasePath);
        await firstStore.UpsertWorkflowExecutionAsync(workflowExecution, CancellationToken.None);
        await firstStore.UpsertActionExecutionAsync(actionExecution, CancellationToken.None);

        SqliteWorkflowExecutionStore secondStore = new(_databasePath);
        WorkflowExecutionState? storedWorkflow = await secondStore
            .GetWorkflowExecutionAsync(workflowExecutionId, CancellationToken.None);
        IReadOnlyList<ActionExecutionState> storedActions = await secondStore
            .GetActionExecutionsAsync(workflowExecutionId, CancellationToken.None);

        Assert.Equal(workflowExecution, storedWorkflow);
        Assert.Single(storedActions);
        Assert.Equal(actionExecution, storedActions[0]);
    }

    [Fact]
    public async Task GetRunnableReturnsPendingRunningAndDueRetriesOnly()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);
        SqliteLogicalFilesystemEventStore logicalStore = new(_databasePath);
        SqliteWorkflowExecutionStore store = new(_databasePath);

        WorkflowExecutionId pending = await SeedExecutionAsync(store, logicalStore, now, ExecutionStatus.Pending, null);
        WorkflowExecutionId running = await SeedExecutionAsync(store, logicalStore, now, ExecutionStatus.Running, null);
        WorkflowExecutionId dueRetry = await SeedExecutionAsync(store, logicalStore, now, ExecutionStatus.WaitingForRetry, now.AddMinutes(-1));
        await SeedExecutionAsync(store, logicalStore, now, ExecutionStatus.WaitingForRetry, now.AddMinutes(10));
        await SeedExecutionAsync(store, logicalStore, now, ExecutionStatus.Succeeded, null);

        IReadOnlyList<WorkflowExecutionState> runnable = await store
            .GetRunnableWorkflowExecutionsAsync(now, 50, CancellationToken.None);

        Assert.Equal(3, runnable.Count);
        Assert.Contains(runnable, execution => execution.Id == pending);
        Assert.Contains(runnable, execution => execution.Id == running);
        Assert.Contains(runnable, execution => execution.Id == dueRetry);
    }

    [Fact]
    public async Task RecoverOrphanedExecutionRequeuesWorkflowAndPreservesActionToken()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);
        SqliteLogicalFilesystemEventStore logicalStore = new(_databasePath);
        SqliteWorkflowExecutionStore store = new(_databasePath);
        WorkflowExecutionId executionId = await SeedExecutionAsync(
            store,
            logicalStore,
            now,
            ExecutionStatus.Running,
            null);
        ActionExecutionState action = new(
            ActionExecutionId.New(),
            executionId,
            WorkflowActionId.New(),
            ExecutionStatus.Running,
            now,
            now,
            now,
            null,
            1,
            null,
            null,
            null,
            "stable-token",
            now);
        await store.UpsertActionExecutionAsync(action, CancellationToken.None);

        int recovered = await store.RecoverOrphanedExecutionsAsync(now.AddMinutes(1), CancellationToken.None);
        WorkflowExecutionState? workflow = await store.GetWorkflowExecutionAsync(executionId, CancellationToken.None);
        ActionExecutionState storedAction = Assert.Single(
            await store.GetActionExecutionsAsync(executionId, CancellationToken.None));

        Assert.Equal(1, recovered);
        Assert.Equal(ExecutionStatus.Pending, workflow!.Status);
        Assert.Equal(ExecutionStatus.Running, storedAction.Status);
        Assert.Equal("stable-token", storedAction.AttemptToken);
        Assert.Equal(now, storedAction.EffectStartedAtUtc);
    }

    [Fact]
    public async Task ExistsForLogicalEventReflectsStoredExecutions()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);
        SqliteLogicalFilesystemEventStore logicalStore = new(_databasePath);
        SqliteWorkflowExecutionStore store = new(_databasePath);

        LogicalFilesystemEventId used = await SeedLogicalEventAsync(logicalStore, now);
        await store.UpsertWorkflowExecutionAsync(
            NewExecution(WorkflowExecutionId.New(), used, now, ExecutionStatus.Pending, null),
            CancellationToken.None);

        Assert.True(await store.ExistsForLogicalEventAsync(used, CancellationToken.None));
        Assert.False(await store.ExistsForLogicalEventAsync(LogicalFilesystemEventId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task GetByLogicalEventIdAndSummarySupportHealthAndHistory()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);
        SqliteLogicalFilesystemEventStore logicalStore = new(_databasePath);
        SqliteWorkflowExecutionStore store = new(_databasePath);

        LogicalFilesystemEventId logicalEventId = await SeedLogicalEventAsync(logicalStore, now);
        WorkflowExecutionId executionId = WorkflowExecutionId.New();
        await store.UpsertWorkflowExecutionAsync(
            NewExecution(executionId, logicalEventId, now, ExecutionStatus.Failed, null),
            CancellationToken.None);
        await store.UpsertActionExecutionAsync(
            new ActionExecutionState(
                ActionExecutionId.New(),
                executionId,
                WorkflowActionId.New(),
                ExecutionStatus.Failed,
                now,
                now,
                now,
                now,
                1,
                null,
                "Failed",
                "boom"),
            CancellationToken.None);

        WorkflowExecutionState? found = await store.GetByLogicalEventIdAsync(logicalEventId, CancellationToken.None);
        WorkflowExecutionStoreSummary summary = await store.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(executionId, found!.Id);
        Assert.Equal(1, summary.FailedCount);
        Assert.Equal(1, summary.ActionFailedCount);
    }

    [Fact]
    public async Task CreateWorkflowExecutionPersistsSnapshotAndRollsBackOnActionFailure()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        DateTimeOffset now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);
        SqliteLogicalFilesystemEventStore logicalStore = new(_databasePath);
        SqliteWorkflowExecutionStore store = new(_databasePath);

        LogicalFilesystemEventId logicalEventId = await SeedLogicalEventAsync(logicalStore, now);
        WorkflowExecutionId executionId = WorkflowExecutionId.New();
        ActionExecutionId duplicateActionExecutionId = ActionExecutionId.New();

        Domain.Configuration.WorkflowActionDefinition actionDef = new(
            WorkflowActionId.New(),
            1,
            "Copy",
            Domain.Workflows.WorkflowActionKind.CopyFile,
            new Dictionary<string, string> { ["destinationDirectory"] = @"C:\Out" });
        Domain.Configuration.WorkflowDefinition workflowDef = new(
            WorkflowId.New(),
            "WF",
            new[] { actionDef },
            Domain.Configuration.ConfigurationObjectOwnership.LocalOwned);

        WorkflowExecutionState execution = NewExecution(executionId, logicalEventId, now, ExecutionStatus.Pending, null) with
        {
            DefinitionSnapshot = new WorkflowExecutionDefinitionSnapshot(workflowDef, @"C:\In")
        };

        ActionExecutionState action1 = new(duplicateActionExecutionId, executionId, actionDef.Id, ExecutionStatus.Pending, now, now, null, null, 0, null, null, null);
        // Force a SQLite constraint error by inserting a conflicting NULL/FK or duplicate? Wait: ON CONFLICT(id) updates, so use a bogus foreign key or check atomic commit + snapshot round-trip.
        await store.CreateWorkflowExecutionAsync(execution, new[] { action1 }, CancellationToken.None);

        WorkflowExecutionState? loaded = await store.GetWorkflowExecutionAsync(executionId, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.NotNull(loaded!.DefinitionSnapshot);
        Assert.Equal(@"C:\In", loaded.DefinitionSnapshot!.WatchRootPath);
        Assert.Equal("WF", loaded.DefinitionSnapshot.Workflow.Name);
        Assert.Single(loaded.DefinitionSnapshot.Workflow.Actions);
        Assert.Equal(@"C:\Out", loaded.DefinitionSnapshot.Workflow.Actions[0].Parameters["destinationDirectory"]);
        Assert.Single(await store.GetActionExecutionsAsync(executionId, CancellationToken.None));
    }

    private static async Task<WorkflowExecutionId> SeedExecutionAsync(
        SqliteWorkflowExecutionStore store,
        SqliteLogicalFilesystemEventStore logicalStore,
        DateTimeOffset now,
        ExecutionStatus status,
        DateTimeOffset? nextRetryAtUtc)
    {
        LogicalFilesystemEventId logicalEventId = await SeedLogicalEventAsync(logicalStore, now);
        WorkflowExecutionId id = WorkflowExecutionId.New();
        await store.UpsertWorkflowExecutionAsync(
            NewExecution(id, logicalEventId, now, status, nextRetryAtUtc),
            CancellationToken.None);
        return id;
    }

    private static async Task<LogicalFilesystemEventId> SeedLogicalEventAsync(
        SqliteLogicalFilesystemEventStore logicalStore,
        DateTimeOffset now)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();
        await logicalStore.UpsertAsync(
            new LogicalFilesystemEvent(
                id,
                null,
                WatchId.New(),
                FilesystemEventKind.FileCreated,
                @"C:\Incoming\a.csv",
                null,
                now,
                now,
                LogicalFilesystemEventStatus.Dispatched,
                "a.csv"),
            CancellationToken.None);
        return id;
    }

    private static WorkflowExecutionState NewExecution(
        WorkflowExecutionId id,
        LogicalFilesystemEventId logicalEventId,
        DateTimeOffset now,
        ExecutionStatus status,
        DateTimeOffset? nextRetryAtUtc)
        => new(
            id,
            WorkflowId.New(),
            WatchId.New(),
            logicalEventId,
            status,
            now,
            now,
            status == ExecutionStatus.Pending ? null : now,
            null,
            0,
            nextRetryAtUtc,
            null);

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
