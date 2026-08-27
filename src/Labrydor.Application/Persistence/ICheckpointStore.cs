using Labrydor.Domain.Watches;

namespace Labrydor.Application.Persistence;

public interface ICheckpointStore
{
    Task UpsertAsync(
        MonitoringCheckpoint checkpoint,
        CancellationToken cancellationToken);

    Task<MonitoringCheckpoint?> GetAsync(
        WatchId watchId,
        string provider,
        string checkpointKind,
        CancellationToken cancellationToken);
}
