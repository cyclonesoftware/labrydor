using Labrydor.Application.Configuration.Serialization;
using Labrydor.Domain.Configuration;

namespace Labrydor.LocalApi.Contracts;

public sealed record EffectiveConfigurationResponse(
    string Authority,
    long? Version,
    IReadOnlyList<WatchSummary> Watches,
    IReadOnlyList<WorkflowSummary> Workflows);

public sealed record WatchSummary(Guid Id, string Name, string RootPath, string MonitoringMode, int FilterCount);

public sealed record WorkflowSummary(Guid Id, string Name, int ActionCount);

/// <summary>
/// Maps the shared configuration document (HTTP body and persisted JSON) into the domain package.
/// </summary>
public static class ConfigurationRequestMapper
{
    public static ConfigurationPackage ToPackage(ConfigurationPackageDocument request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ConfigurationPackageCodec.ToPackage(request);
    }

    public static ConfigurationPackageDocument ToDocument(ConfigurationPackage package)
        => ConfigurationPackageCodec.ToDocument(package);

    public static EffectiveConfigurationResponse ToResponse(Application.Configuration.EffectiveConfiguration configuration)
        => new(
            configuration.Authority.ToString(),
            configuration.Version?.Value,
            configuration.Watches
                .Select(watch => new WatchSummary(watch.Id.Value, watch.Name, watch.RootPath, watch.MonitoringMode.ToString(), watch.Filters.Count))
                .ToList(),
            configuration.Workflows
                .Select(workflow => new WorkflowSummary(workflow.Id.Value, workflow.Name, workflow.Actions.Count))
                .ToList());
}
