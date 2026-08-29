using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Reconciliation;

/// <summary>
/// SQLite-backed durable reconciliation state, one row per watch. The write paths are shaped to keep
/// the state machine correct under concurrent continuity reports:
/// <list type="bullet">
/// <item><description>A request that arrives while a reconciliation is in progress does not reset it,
/// but it does advance <c>requested_at_utc</c> so the run knows a fresh gap occurred.</description></item>
/// <item><description>Completion only marks the watch resolved when no newer request arrived after the
/// run began; otherwise the watch is returned to pending so the new gap is reconciled.</description></item>
/// </list>
/// </summary>
public sealed class SqliteWatchReconciliationStateStore : IWatchReconciliationStateStore
{
    private const int Pending = (int)ReconciliationStatus.Pending;
    private const int InProgress = (int)ReconciliationStatus.InProgress;
    private const int Completed = (int)ReconciliationStatus.Completed;
    private const int Failed = (int)ReconciliationStatus.Failed;

    private readonly string _databasePath;

    public SqliteWatchReconciliationStateStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task RequestAsync(
        WatchId watchId,
        string? reason,
        string? provider,
        DateTimeOffset requestedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO watch_reconciliation_state (
                watch_id,
                status,
                reason,
                provider,
                requested_at_utc,
                started_at_utc,
                completed_at_utc,
                attempts,
                last_error)
            VALUES (
                $watchId,
                $pending,
                $reason,
                $provider,
                $requestedAtUtc,
                NULL,
                NULL,
                0,
                NULL)
            ON CONFLICT(watch_id) DO UPDATE SET
                status = CASE WHEN status = $inProgress THEN $inProgress ELSE $pending END,
                reason = excluded.reason,
                provider = excluded.provider,
                requested_at_utc = excluded.requested_at_utc,
                started_at_utc = CASE WHEN status = $inProgress THEN started_at_utc ELSE NULL END,
                completed_at_utc = CASE WHEN status = $inProgress THEN completed_at_utc ELSE NULL END,
                last_error = CASE WHEN status = $inProgress THEN last_error ELSE NULL END;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$pending", Pending);
        command.Parameters.AddWithValue("$inProgress", InProgress);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$reason", reason);
        SqliteLocalDatabase.AddNullableString(command.Parameters, "$provider", provider);
        command.Parameters.AddWithValue("$requestedAtUtc", SqliteLocalDatabase.FormatDateTime(requestedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task BeginAsync(
        WatchId watchId,
        DateTimeOffset startedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE watch_reconciliation_state
            SET status = $inProgress,
                started_at_utc = $startedAtUtc,
                completed_at_utc = NULL,
                attempts = attempts + 1,
                last_error = NULL
            WHERE watch_id = $watchId;
            """;
        command.Parameters.AddWithValue("$inProgress", InProgress);
        command.Parameters.AddWithValue("$startedAtUtc", SqliteLocalDatabase.FormatDateTime(startedAtUtc));
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task CompleteAsync(
        WatchId watchId,
        DateTimeOffset completedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // Only mark resolved when no newer request arrived after this run began. If one did, return
        // the watch to pending so the new continuity gap is reconciled rather than swallowed.
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE watch_reconciliation_state
            SET status = CASE
                    WHEN started_at_utc IS NOT NULL AND requested_at_utc > started_at_utc THEN $pending
                    ELSE $completed
                END,
                completed_at_utc = $completedAtUtc,
                reason = CASE
                    WHEN started_at_utc IS NOT NULL AND requested_at_utc > started_at_utc THEN reason
                    ELSE NULL
                END,
                last_error = NULL
            WHERE watch_id = $watchId AND status = $inProgress;
            """;
        command.Parameters.AddWithValue("$pending", Pending);
        command.Parameters.AddWithValue("$completed", Completed);
        command.Parameters.AddWithValue("$inProgress", InProgress);
        command.Parameters.AddWithValue("$completedAtUtc", SqliteLocalDatabase.FormatDateTime(completedAtUtc));
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task FailAsync(
        WatchId watchId,
        string error,
        DateTimeOffset failedAtUtc,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            throw new ArgumentException("Reconciliation failure reason must not be blank.", nameof(error));
        }

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            UPDATE watch_reconciliation_state
            SET status = $failed,
                completed_at_utc = $failedAtUtc,
                last_error = $error
            WHERE watch_id = $watchId;
            """;
        command.Parameters.AddWithValue("$failed", Failed);
        command.Parameters.AddWithValue("$failedAtUtc", SqliteLocalDatabase.FormatDateTime(failedAtUtc));
        command.Parameters.AddWithValue("$error", error);
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WatchReconciliationState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                watch_id,
                status,
                reason,
                provider,
                requested_at_utc,
                started_at_utc,
                completed_at_utc,
                attempts,
                last_error
            FROM watch_reconciliation_state
            WHERE watch_id = $watchId;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return Map(reader);
    }

    public async Task<IReadOnlyList<WatchReconciliationState>> ListUnresolvedAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                watch_id,
                status,
                reason,
                provider,
                requested_at_utc,
                started_at_utc,
                completed_at_utc,
                attempts,
                last_error
            FROM watch_reconciliation_state
            WHERE status IN ($pending, $inProgress, $failed)
            ORDER BY requested_at_utc DESC;
            """;
        command.Parameters.AddWithValue("$pending", Pending);
        command.Parameters.AddWithValue("$inProgress", InProgress);
        command.Parameters.AddWithValue("$failed", Failed);

        List<WatchReconciliationState> states = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            states.Add(Map(reader));
        }

        return states;
    }

    private static WatchReconciliationState Map(SqliteDataReader reader)
        => new(
            new WatchId(Guid.Parse(reader.GetString(0))),
            (ReconciliationStatus)reader.GetInt32(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(4)),
            reader.IsDBNull(5) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(5)),
            reader.IsDBNull(6) ? null : SqliteLocalDatabase.ParseDateTime(reader.GetString(6)),
            reader.GetInt32(7),
            reader.IsDBNull(8) ? null : reader.GetString(8));
}
