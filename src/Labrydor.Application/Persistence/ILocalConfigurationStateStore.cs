using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Persistence;

public interface ILocalConfigurationStateStore
{
    Task SetActiveVersionAsync(
        ConfigurationVersion version,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken);

    Task<ConfigurationVersion?> GetActiveVersionAsync(CancellationToken cancellationToken);
}
