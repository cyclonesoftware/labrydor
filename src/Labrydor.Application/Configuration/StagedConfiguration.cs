using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// A validated configuration package that has been staged but not yet activated.
/// </summary>
/// <remarks>
/// Staging persists a candidate configuration without disturbing the currently active configuration,
/// so activation can be a separate, transactional step.
/// </remarks>
public sealed record StagedConfiguration(ConfigurationPackage Package, DateTimeOffset StagedAtUtc)
{
    public ConfigurationVersion Version => Package.Version;
}
