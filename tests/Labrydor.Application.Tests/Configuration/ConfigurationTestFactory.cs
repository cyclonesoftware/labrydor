using Labrydor.Application.Configuration;
using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Configuration;

/// <summary>
/// Shared helpers for constructing valid configuration definitions and wiring the configuration
/// services under test.
/// </summary>
internal static class ConfigurationTestFactory
{
    public static WorkflowDefinition Workflow(
        WorkflowId? id = null,
        string name = "Import",
        ConfigurationObjectOwnership ownership = ConfigurationObjectOwnership.LocalOwned)
        => new(
            id ?? WorkflowId.New(),
            name,
            new[] { new WorkflowActionDefinition(WorkflowActionId.New(), 1, "Copy", WorkflowActionKind.CopyFile) },
            ownership);

    public static WatchDefinition Watch(
        WatchId? id = null,
        string name = "Incoming",
        string rootPath = @"C:\Incoming",
        WorkflowId? workflowId = null,
        ConfigurationObjectOwnership ownership = ConfigurationObjectOwnership.LocalOwned)
        => new(
            id ?? WatchId.New(),
            name,
            rootPath,
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated },
            workflowId,
            ownership);

    public static ConfigurationPackage Package(
        long version = 1,
        IReadOnlyList<WatchDefinition>? watches = null,
        IReadOnlyList<WorkflowDefinition>? workflows = null)
        => new(
            new ConfigurationVersion(version),
            watches ?? Array.Empty<WatchDefinition>(),
            workflows ?? Array.Empty<WorkflowDefinition>());

    public static ConfigurationPackageValidator PackageValidator()
        => new(new WatchDefinitionValidator(), new WorkflowDefinitionValidator());

    public sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; set; }
    }
}
