using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;
using Labrydor.LocalApi.Console;
using Xunit;

namespace Labrydor.LocalApi.Tests;

public sealed class WorkflowEditorBuilderTests
{
    private static EffectiveConfiguration Empty => EffectiveConfiguration.None(ManagementAuthority.Local);
    private static WorkflowEditorDocument Draft() => new()
    {
        Name = "Archive arrivals", WatchName = "Incoming", RootPath = Path.GetTempPath(),
        Steps = [new() { Name = "Log", Kind = "WriteStructuredLog", Parameters = new() { ["message"] = "arrived" } }]
    };

    [Fact]
    public void NewDraftBuildsWatchAndWorkflowTogetherWithFilters()
    {
        WorkflowEditorDocument draft = Draft(); draft.IncludePatterns = "*.pdf\n*.csv"; draft.ExcludePatterns = "*.tmp";
        WorkflowEditorBuild result = WorkflowEditorBuilder.Build(draft, Empty);
        Assert.Empty(result.Errors); Assert.NotNull(result.Package); Assert.NotNull(result.TestWatch);
        Assert.Equal(result.Workflow!.Id, result.TestWatch.WorkflowId);
        Assert.Equal(3, result.TestWatch.Filters.Count);
        Assert.Equal("Information", result.Workflow.Actions[0].Parameters["level"]);
        Assert.Contains(result.Impact, item => item.Contains("Create and start", StringComparison.Ordinal));
    }

    [Fact]
    public void ExistingEditPreservesIdsDelimitersCustomParametersAndWatchFilters()
    {
        const string script = "Write-Output 'a|b;c=d'\nWrite-Output $env:TEST";
        WorkflowActionDefinition action = new(WorkflowActionId.New(), 7, "Script", WorkflowActionKind.ExecutePowerShell,
            new Dictionary<string,string> { ["script"] = script, ["environment.TEST"] = "a;b|c=d" });
        WorkflowDefinition workflow = new(WorkflowId.New(), "Original", [action], ConfigurationObjectOwnership.LocalOwned);
        WatchDefinition watch = new(WatchId.New(), "Existing", Path.GetTempPath(), WatchMonitoringMode.Polling,
            [FilesystemEventKind.FileModified], workflow.Id, ConfigurationObjectOwnership.LocalOwned,
            [new(WatchFilterEffect.Exclude, WatchFilterKind.NameWildcard, "*.tmp")]);
        EffectiveConfiguration current = new(ManagementAuthority.Local, new(3), [watch], [workflow]);
        WorkflowEditorDocument draft = WorkflowEditorBuilder.FromWorkflow(workflow, 3); draft.Name = "Edited";
        WorkflowEditorBuild result = WorkflowEditorBuilder.Build(draft, current);
        Assert.Empty(result.Errors); Assert.Equal(workflow.Id, result.Workflow!.Id);
        Assert.Equal(action.Id, result.Workflow.Actions[0].Id); Assert.Equal(1, result.Workflow.Actions[0].Order);
        Assert.Equal(script, result.Workflow.Actions[0].Parameters["script"]);
        Assert.Equal("a;b|c=d", result.Workflow.Actions[0].Parameters["environment.TEST"]);
        Assert.Same(watch, result.TestWatch);
    }

    [Fact]
    public void AttachingExistingWatchPreservesItsSettingsAndReportsReplacement()
    {
        WorkflowDefinition old = new(WorkflowId.New(), "Old sequence", [], ConfigurationObjectOwnership.LocalOwned);
        WatchDefinition watch = new(WatchId.New(), "Existing", Path.GetTempPath(), WatchMonitoringMode.Polling,
            [FilesystemEventKind.FileModified], old.Id, ConfigurationObjectOwnership.LocalOwned,
            [new(WatchFilterEffect.Include, WatchFilterKind.NameWildcard, "*.csv")]);
        WorkflowEditorDocument draft = Draft(); draft.ExpectedVersion = 2; draft.TriggerMode = "existing"; draft.WatchId = watch.Id.Value;
        WorkflowEditorBuild result = WorkflowEditorBuilder.Build(draft, new(ManagementAuthority.Local, new(2), [watch], [old]));
        Assert.Empty(result.Errors); Assert.Equal(watch.Id, result.TestWatch!.Id);
        Assert.Equal(watch.MonitoringMode, result.TestWatch.MonitoringMode); Assert.Same(watch.Filters, result.TestWatch.Filters);
        Assert.Same(watch.EventKinds, result.TestWatch.EventKinds); Assert.Contains(result.Impact, item => item.Contains("Old sequence", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("delete", "steps.0.riskConfirmed")]
    [InlineData("missing", "steps.0.parameters.destinationDirectory")]
    [InlineData("secret", "steps.0.parameters.smtpPasswordSecret")]
    [InlineData("stale", "configuration")]
    [InlineData("empty-id", "steps.0")]
    public void InvalidDraftsReturnFieldErrors(string kind, string expectedField)
    {
        WorkflowEditorDocument draft = Draft();
        switch (kind)
        {
            case "delete": draft.Steps[0].Kind = "DeleteFile"; break;
            case "missing": draft.Steps[0].Kind = "CopyFile"; break;
            case "secret": draft.Steps[0].Kind = "SendEmail"; draft.Steps[0].Parameters["smtpPasswordSecret"] = "plaintext"; break;
            case "stale": draft.ExpectedVersion = 3; break;
            case "empty-id": draft.Steps[0].Id = Guid.Empty; break;
        }
        WorkflowEditorBuild result = WorkflowEditorBuilder.Build(draft, Empty);
        Assert.Contains(expectedField, result.Errors.Keys); Assert.Null(result.Package);
    }

    [Fact]
    public void ExternallyManagedWorkflowCannotBeEditedLocally()
    {
        WorkflowDefinition workflow = new(WorkflowId.New(), "Managed", [], ConfigurationObjectOwnership.EnterpriseManaged);
        WorkflowEditorDocument draft = WorkflowEditorBuilder.FromWorkflow(workflow, 1);
        Assert.Contains("name", WorkflowEditorBuilder.Build(draft, new(ManagementAuthority.Local, new(1), [], [workflow])).Errors.Keys);
    }
}
