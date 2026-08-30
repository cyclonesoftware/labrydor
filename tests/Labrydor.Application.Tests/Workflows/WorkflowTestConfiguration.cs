using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Workflows;

/// <summary>Builds effective configurations and a fake reader for workflow engine tests.</summary>
internal sealed class WorkflowTestConfiguration : IEffectiveConfigurationReader
{
    private EffectiveConfiguration _configuration =
        EffectiveConfiguration.None(ManagementAuthority.Local);

    public Task<EffectiveConfiguration> ReadAsync(CancellationToken cancellationToken)
        => Task.FromResult(_configuration);

    public void Set(EffectiveConfiguration configuration) => _configuration = configuration;

    public static WatchDefinition Watch(
        WatchId id,
        WorkflowId? workflowId,
        string rootPath = @"C:\Incoming",
        IReadOnlyList<WatchFilter>? filters = null)
        => new(
            id,
            "Incoming",
            rootPath,
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated },
            workflowId,
            ConfigurationObjectOwnership.LocalOwned,
            filters);

    public static WorkflowDefinition Workflow(WorkflowId id, params WorkflowActionDefinition[] actions)
        => new(id, "Workflow", actions, ConfigurationObjectOwnership.LocalOwned);

    public static WorkflowActionDefinition Action(int order, WorkflowActionKind kind)
        => new(WorkflowActionId.New(), order, $"Action {order}", kind);

    public static EffectiveConfiguration Configuration(WatchDefinition watch, WorkflowDefinition workflow)
        => new(
            ManagementAuthority.Local,
            new ConfigurationVersion(1),
            new[] { watch },
            new[] { workflow });
}
