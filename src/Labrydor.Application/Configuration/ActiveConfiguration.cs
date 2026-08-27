using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// The configuration package an Agent is currently running.
/// </summary>
/// <remarks>
/// The active configuration is the Agent's local source of truth for what actually ran. It records the
/// version it replaced so activation history and rollbacks can be reasoned about.
/// </remarks>
public sealed record ActiveConfiguration(
    ConfigurationPackage Package,
    DateTimeOffset ActivatedAtUtc,
    ConfigurationVersion? PreviousVersion)
{
    public ConfigurationVersion Version => Package.Version;
}
