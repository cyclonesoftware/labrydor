using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.LocalApi.Contracts;

public sealed record PackageRequest(int Version, WatchRequest[] Watches, WorkflowRequest[] Workflows);

public sealed record WatchRequest(
    Guid? Id,
    string Name,
    string RootPath,
    string MonitoringMode,
    string[] EventKinds,
    Guid? WorkflowId,
    FilterRequest[]? Filters);

public sealed record FilterRequest(
    string Effect,
    string Kind,
    string? Pattern,
    string? Comparison,
    long? Threshold,
    DateTimeOffset? TimestampUtc,
    string? Attribute);

public sealed record WorkflowRequest(Guid? Id, string Name, ActionRequest[] Actions);

public sealed record ActionRequest(Guid? Id, int Order, string Name, string Kind, Dictionary<string, string>? Parameters);

public sealed record EffectiveConfigurationResponse(
    string Authority,
    long? Version,
    IReadOnlyList<WatchSummary> Watches,
    IReadOnlyList<WorkflowSummary> Workflows);

public sealed record WatchSummary(Guid Id, string Name, string RootPath, string MonitoringMode, int FilterCount);

public sealed record WorkflowSummary(Guid Id, string Name, int ActionCount);

/// <summary>Maps the API request DTOs into the domain configuration package.</summary>
public static class ConfigurationRequestMapper
{
    public static ConfigurationPackage ToPackage(PackageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        WatchDefinition[] watches = (request.Watches ?? Array.Empty<WatchRequest>())
            .Select(ToWatch)
            .ToArray();
        WorkflowDefinition[] workflows = (request.Workflows ?? Array.Empty<WorkflowRequest>())
            .Select(ToWorkflow)
            .ToArray();

        return new ConfigurationPackage(new ConfigurationVersion(request.Version), watches, workflows);
    }

    private static WatchDefinition ToWatch(WatchRequest request)
        => new(
            new WatchId(request.Id ?? Guid.NewGuid()),
            request.Name,
            request.RootPath,
            Enum.Parse<WatchMonitoringMode>(request.MonitoringMode, ignoreCase: true),
            (request.EventKinds ?? Array.Empty<string>())
                .Select(kind => Enum.Parse<FilesystemEventKind>(kind, ignoreCase: true))
                .ToArray(),
            request.WorkflowId is { } workflowId ? new WorkflowId(workflowId) : null,
            ConfigurationObjectOwnership.LocalOwned,
            (request.Filters ?? Array.Empty<FilterRequest>()).Select(ToFilter).ToArray());

    private static WatchFilter ToFilter(FilterRequest request)
        => new(
            Enum.Parse<WatchFilterEffect>(request.Effect, ignoreCase: true),
            Enum.Parse<WatchFilterKind>(request.Kind, ignoreCase: true),
            request.Pattern,
            request.Comparison is null ? null : Enum.Parse<WatchFilterComparison>(request.Comparison, ignoreCase: true),
            request.Threshold,
            request.TimestampUtc,
            request.Attribute is null ? null : Enum.Parse<WatchFileAttributes>(request.Attribute, ignoreCase: true));

    private static WorkflowDefinition ToWorkflow(WorkflowRequest request)
        => new(
            new WorkflowId(request.Id ?? Guid.NewGuid()),
            request.Name,
            (request.Actions ?? Array.Empty<ActionRequest>()).Select(ToAction).ToArray(),
            ConfigurationObjectOwnership.LocalOwned);

    private static WorkflowActionDefinition ToAction(ActionRequest request)
        => new(
            new WorkflowActionId(request.Id ?? Guid.NewGuid()),
            request.Order,
            request.Name,
            Enum.Parse<WorkflowActionKind>(request.Kind, ignoreCase: true),
            request.Parameters);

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
