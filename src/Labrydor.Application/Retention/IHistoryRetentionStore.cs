namespace Labrydor.Application.Retention;

public interface IHistoryRetentionStore
{
    Task<RetentionBatchResult> PruneBatchAsync(
        DateTimeOffset nowUtc,
        DataRetentionOptions options,
        CancellationToken cancellationToken);

    Task<RetentionSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);

    Task<int?> UpdateAuditRetentionDaysAsync(
        int auditRetentionDays,
        CancellationToken cancellationToken);

    Task<bool> MaintainStorageAsync(
        DateTimeOffset maintainedAtUtc,
        int incrementalVacuumPages,
        CancellationToken cancellationToken);
}
