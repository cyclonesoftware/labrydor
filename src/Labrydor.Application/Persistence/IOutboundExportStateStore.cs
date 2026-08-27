namespace Labrydor.Application.Persistence;

public interface IOutboundExportStateStore
{
    Task UpsertAsync(
        OutboundExportState exportState,
        CancellationToken cancellationToken);

    Task<OutboundExportState?> GetAsync(
        string streamName,
        CancellationToken cancellationToken);
}
