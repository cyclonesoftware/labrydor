using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Configuration;

public sealed class ConfigurationValidatorTests
{
    private readonly ConfigurationPackageValidator _packageValidator = ConfigurationTestFactory.PackageValidator();

    [Fact]
    public void ValidPackageHasNoErrors()
    {
        WorkflowDefinition workflow = ConfigurationTestFactory.Workflow();
        WatchDefinition watch = ConfigurationTestFactory.Watch(workflowId: workflow.Id);
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            watches: new[] { watch },
            workflows: new[] { workflow });

        ConfigurationValidationResult result = _packageValidator.Validate(package);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void WatchValidatorReportsAllStructuralProblems()
    {
        WatchDefinition watch = new(
            WatchId.New(),
            " ",
            " ",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated, FilesystemEventKind.FileCreated },
            workflowId: null,
            ConfigurationObjectOwnership.LocalOwned);

        ConfigurationValidationResult result = new WatchDefinitionValidator().Validate(watch);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == ConfigurationErrorCodes.WatchNameRequired);
        Assert.Contains(result.Errors, error => error.Code == ConfigurationErrorCodes.WatchRootPathRequired);
        Assert.Contains(result.Errors, error => error.Code == ConfigurationErrorCodes.WatchEventKindsDuplicated);
    }

    [Fact]
    public void WorkflowValidatorRejectsDuplicateActionOrders()
    {
        WorkflowDefinition workflow = new(
            WorkflowId.New(),
            "Import",
            new[]
            {
                new WorkflowActionDefinition(WorkflowActionId.New(), 1, "First", WorkflowActionKind.CopyFile),
                new WorkflowActionDefinition(WorkflowActionId.New(), 1, "Second", WorkflowActionKind.MoveFile)
            },
            ConfigurationObjectOwnership.LocalOwned);

        ConfigurationValidationResult result = new WorkflowDefinitionValidator().Validate(workflow);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == ConfigurationErrorCodes.WorkflowActionOrderNotUnique);
    }

    [Fact]
    public void PackageValidatorRejectsDuplicateWatchIds()
    {
        WatchId sharedId = WatchId.New();
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            watches: new[]
            {
                ConfigurationTestFactory.Watch(id: sharedId),
                ConfigurationTestFactory.Watch(id: sharedId, name: "Other", rootPath: @"C:\Other")
            });

        ConfigurationValidationResult result = _packageValidator.Validate(package);

        Assert.Contains(result.Errors, error => error.Code == ConfigurationErrorCodes.PackageWatchIdDuplicated);
    }

    [Fact]
    public void PackageValidatorRejectsUnresolvedWorkflowReference()
    {
        WatchDefinition watch = ConfigurationTestFactory.Watch(workflowId: WorkflowId.New());
        ConfigurationPackage package = ConfigurationTestFactory.Package(watches: new[] { watch });

        ConfigurationValidationResult result = _packageValidator.Validate(package);

        Assert.Contains(
            result.Errors,
            error => error.Code == ConfigurationErrorCodes.PackageWatchWorkflowReferenceMissing);
    }
}
