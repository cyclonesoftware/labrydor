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
            "locked file");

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
