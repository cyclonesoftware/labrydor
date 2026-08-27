using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Validates a configuration package and stages it for later activation.
/// </summary>
/// <remarks>
/// Staging never disturbs the active configuration. A package is staged only when it passes structural
/// validation and the current management authority permits the ownership of every object it contains.
/// </remarks>
public interface IConfigurationStager
{
    Task<ConfigurationStagingResult> StageAsync(
        ConfigurationPackage package,
        CancellationToken cancellationToken);
}
