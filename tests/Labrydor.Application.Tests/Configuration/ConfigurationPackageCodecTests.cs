using Labrydor.Application.Configuration.Serialization;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Configuration;

public sealed class ConfigurationPackageCodecTests
{
    [Fact]
    public void RoundTripsValueObjectsFiltersAndActionParameters()
    {
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();
        WorkflowActionId actionId = WorkflowActionId.New();
        DateTimeOffset modifiedAfter = new(2026, 9, 4, 12, 0, 0, TimeSpan.Zero);

        ConfigurationPackage original = new(
            new ConfigurationVersion(3),
            new[]
            {
                new WatchDefinition(
                    watchId,
                    "Incoming",
                    @"C:\Incoming",
                    WatchMonitoringMode.UsnJournal,
                    new[] { FilesystemEventKind.FileCreated, FilesystemEventKind.FileRenamed },
                    workflowId,
                    ConfigurationObjectOwnership.LocalOwned,
                    new[]
                    {
                        WatchFilter.Wildcard(WatchFilterEffect.Include, "*.csv"),
                        WatchFilter.Size(WatchFilterEffect.Exclude, WatchFilterComparison.GreaterThan, 1024),
                        WatchFilter.ModifiedAfter(WatchFilterEffect.Include, modifiedAfter),
                        WatchFilter.HasAttribute(WatchFilterEffect.Exclude, WatchFileAttributes.Hidden)
                    })
            },
            new[]
            {
                new WorkflowDefinition(
                    workflowId,
                    "Import",
                    new[]
                    {
                        new WorkflowActionDefinition(
                            actionId,
                            1,
                            "Copy",
                            WorkflowActionKind.CopyFile,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["source"] = "{event.path}",
                                ["destination"] = @"D:\Archive"
                            })
                    },
                    ConfigurationObjectOwnership.LocalOwned)
            });

        string json = ConfigurationPackageCodec.Serialize(original);
        ConfigurationPackage restored = ConfigurationPackageCodec.Deserialize(json);

        Assert.Contains("\"formatVersion\":1", json, StringComparison.Ordinal);
        Assert.Contains("\"watches\"", json, StringComparison.Ordinal);
        Assert.Equal(original.Version, restored.Version);

        WatchDefinition watch = Assert.Single(restored.Watches);
        Assert.Equal(watchId, watch.Id);
        Assert.Equal(WatchMonitoringMode.UsnJournal, watch.MonitoringMode);
        Assert.Equal(workflowId, watch.WorkflowId);
        Assert.Equal(4, watch.Filters.Count);
        Assert.Equal("*.csv", watch.Filters[0].Pattern);
        Assert.Equal(1024, watch.Filters[1].Threshold);
        Assert.Equal(modifiedAfter, watch.Filters[2].TimestampUtc);
        Assert.Equal(WatchFileAttributes.Hidden, watch.Filters[3].Attribute);

        WorkflowDefinition workflow = Assert.Single(restored.Workflows);
        Assert.Equal(workflowId, workflow.Id);
        WorkflowActionDefinition action = Assert.Single(workflow.Actions);
        Assert.Equal(actionId, action.Id);
        Assert.Equal("{event.path}", action.Parameters["source"]);
        Assert.Equal(@"D:\Archive", action.Parameters["destination"]);
    }

    [Fact]
    public void RoundTripsThroughTheSharedDocumentUsedByTheLocalApi()
    {
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            version: 2,
            watches: new[] { ConfigurationTestFactory.Watch() },
            workflows: new[] { ConfigurationTestFactory.Workflow() });

        ConfigurationPackageDocument document = ConfigurationPackageCodec.ToDocument(package);
        ConfigurationPackage restored = ConfigurationPackageCodec.ToPackage(document);

        Assert.Equal(package.Version, restored.Version);
        Assert.Equal(package.Watches[0].Id, restored.Watches[0].Id);
        Assert.Equal(package.Workflows[0].Id, restored.Workflows[0].Id);
        Assert.Equal(package.Workflows[0].Actions[0].Parameters, restored.Workflows[0].Actions[0].Parameters);
    }

    [Fact]
    public void RejectsUnknownFormatVersion()
    {
        string json = """{"formatVersion":99,"package":{"version":1,"watches":[],"workflows":[]}}""";

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => ConfigurationPackageCodec.Deserialize(json));

        Assert.Contains("format version 99", exception.Message, StringComparison.Ordinal);
    }
}
