using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Workflows;

public sealed class SqliteWorkflowExecutionStore : IWorkflowExecutionStore
{
    private readonly string _databasePath;

    public SqliteWorkflowExecutionStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task UpsertWorkflowExecutionAsync(
        WorkflowExecutionState execution,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(execution);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO workflow_executions (
                id,
                workflow_id,
                watch_id,
                logical_event_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                retry_count,
                next_retry_at_utc,
                last_error)
            VALUES (
                $id,
                $workflowId,
                $watchId,
                $logicalEventId,
                $status,
                $createdAtUtc,
                $updatedAtUtc,
                $startedAtUtc,
                $completedAtUtc,
                $retryCount,
                $nextRetryAtUtc,
                $lastError)
            ON CONFLICT(id) DO UPDATE SET
                workflow_id = excluded.workflow_id,
                watch_id = excluded.watch_id,
                logical_event_id = excluded.logical_event_id,
                status = excluded.status,
                created_at_utc = excluded.created_at_utc,
                updated_at_utc = excluded.updated_at_utc,
                started_at_utc = excluded.started_at_utc,
                completed_at_utc = excluded.completed_at_utc,
                retry_count = excluded.retry_count,
                next_retry_at_utc = excluded.next_retry_at_utc,
                last_error = excluded.last_error;
            """;
        AddWorkflowExecutionParameters(command, execution);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkflowExecutionState?> GetWorkflowExecutionAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                workflow_id,
                watch_id,
                logical_event_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                retry_count,
                next_retry_at_utc,
                last_error
            FROM workflow_executions
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", executionId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadWorkflowExecution(reader);
    }

    public async Task<IReadOnlyList<WorkflowExecutionState>> GetRunnableWorkflowExecutionsAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                workflow_id,
                watch_id,
                logical_event_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                retry_count,
                next_retry_at_utc,
                last_error
            FROM workflow_executions
            WHERE status IN ($pending, $running)
                OR (status = $waitingForRetry AND next_retry_at_utc IS NOT NULL AND next_retry_at_utc <= $dueAtUtc)
            ORDER BY created_at_utc, id
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$pending", (int)ExecutionStatus.Pending);
        command.Parameters.AddWithValue("$running", (int)ExecutionStatus.Running);
        command.Parameters.AddWithValue("$waitingForRetry", (int)ExecutionStatus.WaitingForRetry);
        command.Parameters.AddWithValue("$dueAtUtc", SqliteLocalDatabase.FormatDateTime(dueAtUtc));
        command.Parameters.AddWithValue("$limit", limit);

        List<WorkflowExecutionState> executions = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            executions.Add(ReadWorkflowExecution(reader));
        }

        return executions;
    }

    public async Task<IReadOnlyList<WorkflowExecutionState>> GetRecentWorkflowExecutionsAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be greater than zero.");
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                workflow_id,
                watch_id,
                logical_event_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                retry_count,
                next_retry_at_utc,
                last_error
            FROM workflow_executions
            ORDER BY updated_at_utc DESC, id
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        List<WorkflowExecutionState> executions = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            executions.Add(ReadWorkflowExecution(reader));
        }

        return executions;
    }

    public async Task<bool> ExistsForLogicalEventAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT 1
            FROM workflow_executions
            WHERE logical_event_id = $logicalEventId
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$logicalEventId", logicalEventId.ToString());

        object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null;
    }

    public async Task UpsertActionExecutionAsync(
        ActionExecutionState execution,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(execution);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO action_executions (
                id,
                workflow_execution_id,
                action_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                attempt,
                next_retry_at_utc,
                result_code,
                error)
            VALUES (
                $id,
                $workflowExecutionId,
                $actionId,
                $status,
                $createdAtUtc,
                $updatedAtUtc,
                $startedAtUtc,
                $completedAtUtc,
                $attempt,
                $nextRetryAtUtc,
                $resultCode,
                $error)
            ON CONFLICT(id) DO UPDATE SET
                workflow_execution_id = excluded.workflow_execution_id,
                action_id = excluded.action_id,
                status = excluded.status,
                created_at_utc = excluded.created_at_utc,
                updated_at_utc = excluded.updated_at_utc,
                started_at_utc = excluded.started_at_utc,
                completed_at_utc = excluded.completed_at_utc,
                attempt = excluded.attempt,
                next_retry_at_utc = excluded.next_retry_at_utc,
                result_code = excluded.result_code,
                error = excluded.error;
            """;
        AddActionExecutionParameters(command, execution);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ActionExecutionState>> GetActionExecutionsAsync(
        WorkflowExecutionId workflowExecutionId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                workflow_execution_id,
                action_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                attempt,
                next_retry_at_utc,
                result_code,
                error
            FROM action_executions
            WHERE workflow_execution_id = $workflowExecutionId
            ORDER BY created_at_utc, id;
            """;
        command.Parameters.AddWithValue("$workflowExecutionId", workflowExecutionId.ToString());

        List<ActionExecutionState> executions = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            executions.Add(ReadActionExecution(reader));
        }

        return executions;
    }

    public async Task<WorkflowExecutionState?> GetByLogicalEventIdAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                id,
                workflow_id,
                watch_id,
                logical_event_id,
                status,
                created_at_utc,
                updated_at_utc,
                started_at_utc,
                completed_at_utc,
                retry_count,
                next_retry_at_utc,
                last_error
            FROM workflow_executions
            WHERE logical_event_id = $logicalEventId
            ORDER BY created_at_utc DESC, id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$logicalEventId", logicalEventId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return ReadWorkflowExecution(reader);
    }

    public async Task<WorkflowExecutionStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        long pending = 0;
        long running = 0;
        long succeeded = 0;
        long failed = 0;
        long waiting = 0;
        long actionsSucceeded = 0;
        long actionsFailed = 0;

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand workflowCommand = connection.CreateCommand();
        workflowCommand.CommandText =
            """
            SELECT status, COUNT(*)
            FROM workflow_executions
            GROUP BY status;
            """;

        await using (SqliteDataReader reader = await workflowCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                ExecutionStatus status = (ExecutionStatus)reader.GetInt32(0);
                long count = reader.GetInt64(1);
                switch (status)
                {
                    case ExecutionStatus.Pending:
                        pending = count;
                        break;
                    case ExecutionStatus.Running:
                        running = count;
                        break;
                    case ExecutionStatus.Succeeded:
                        succeeded = count;
                        break;
                    case ExecutionStatus.Failed:
                        failed = count;
                        break;
                    case ExecutionStatus.WaitingForRetry:
                        waiting = count;
                        break;
                }
            }
        }

        await using SqliteCommand actionCommand = connection.CreateCommand();
        actionCommand.CommandText =
            """
            SELECT status, COUNT(*)
            FROM action_executions
            GROUP BY status;
            """;

        await using (SqliteDataReader reader = await actionCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                ExecutionStatus status = (ExecutionStatus)reader.GetInt32(0);
                long count = reader.GetInt64(1);
                if (status == ExecutionStatus.Succeeded)
                {
                    actionsSucceeded = count;
                }
                else if (status == ExecutionStatus.Failed)
                {
                    actionsFailed = count;
                }
            }
        }

        return new WorkflowExecutionStoreSummary(
            pending,
            running,
            succeeded,
            failed,
            waiting,
            actionsSucceeded,
            actionsFailed);
    }

    private static void AddWorkflowExecutionParameters(
        SqliteCommand command,
        WorkflowExecutionState execution)
    {
        command.Parameters.AddWithValue("$id", execution.Id.ToString());
        command.Parameters.AddWithValue("$workflowId", execution.WorkflowId.ToString());
        command.Parameters.AddWithValue("$watchId", execution.WatchId.ToString());
        command.Parameters.AddWithValue("$logicalEventId", execution.LogicalEventId.ToString());
        command.Parameters.AddWithValue("$status", (int)execution.Status);
        command.Parameters.AddWithValue("$createdAtUtc", SqliteLocalDatabase.FormatDateTime(execution.CreatedAtUtc));
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(execution.UpdatedAtUtc));
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$startedAtUtc", execution.StartedAtUtc);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$completedAtUtc", execution.CompletedAtUtc);
        command.Parameters.AddWithValue("$retryCount", execution.RetryCount);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$nextRetryAtUtc", execution.NextRetryAtUtc);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$lastError", execution.LastError);
    }

    private static void AddActionExecutionParameters(
        SqliteCommand command,
        ActionExecutionState execution)
    {
        command.Parameters.AddWithValue("$id", execution.Id.ToString());
        command.Parameters.AddWithValue("$workflowExecutionId", execution.WorkflowExecutionId.ToString());
        command.Parameters.AddWithValue("$actionId", execution.ActionId.ToString());
        command.Parameters.AddWithValue("$status", (int)execution.Status);
        command.Parameters.AddWithValue("$createdAtUtc", SqliteLocalDatabase.FormatDateTime(execution.CreatedAtUtc));
        command.Parameters.AddWithValue("$updatedAtUtc", SqliteLocalDatabase.FormatDateTime(execution.UpdatedAtUtc));
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$startedAtUtc", execution.StartedAtUtc);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$completedAtUtc", execution.CompletedAtUtc);
        command.Parameters.AddWithValue("$attempt", execution.Attempt);
        SqliteLocalDatabase.AddNullableDateTime(command.Parameters, "$nextRetryAtUtc", execution.NextRetryAtUtc);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$resultCode", execution.ResultCode);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$error", execution.Error);
    }

    private static WorkflowExecutionState ReadWorkflowExecution(SqliteDataReader reader)
    {
        return new WorkflowExecutionState(
            new WorkflowExecutionId(Guid.Parse(reader.GetString(0))),
            new WorkflowId(Guid.Parse(reader.GetString(1))),
            new WatchId(Guid.Parse(reader.GetString(2))),
            new LogicalFilesystemEventId(Guid.Parse(reader.GetString(3))),
            (ExecutionStatus)reader.GetInt32(4),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(5)),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
            reader.IsDBNull(7) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(7)),
            reader.IsDBNull(8) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(8)),
            reader.GetInt32(9),
            reader.IsDBNull(10) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(10)),
            reader.IsDBNull(11) ? null : reader.GetString(11));
    }

    private static ActionExecutionState ReadActionExecution(SqliteDataReader reader)
    {
        return new ActionExecutionState(
            new ActionExecutionId(Guid.Parse(reader.GetString(0))),
            new WorkflowExecutionId(Guid.Parse(reader.GetString(1))),
            new WorkflowActionId(Guid.Parse(reader.GetString(2))),
            (ExecutionStatus)reader.GetInt32(3),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(4)),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(5)),
            reader.IsDBNull(6) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
            reader.IsDBNull(7) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(7)),
            reader.GetInt32(8),
            reader.IsDBNull(9) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(9)),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetString(11));
    }
}
