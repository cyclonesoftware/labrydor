using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IConfigurationPackageValidator"/> composing the per-definition validators with
/// package-level integrity rules.
/// </summary>
public sealed class ConfigurationPackageValidator : IConfigurationPackageValidator
{
    private readonly IWatchDefinitionValidator _watchValidator;
    private readonly IWorkflowDefinitionValidator _workflowValidator;

    public ConfigurationPackageValidator(
        IWatchDefinitionValidator watchValidator,
        IWorkflowDefinitionValidator workflowValidator)
    {
        _watchValidator = watchValidator ?? throw new ArgumentNullException(nameof(watchValidator));
        _workflowValidator = workflowValidator ?? throw new ArgumentNullException(nameof(workflowValidator));
    }

    public ConfigurationValidationResult Validate(ConfigurationPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        List<ConfigurationValidationError> errors = new();

        foreach (WorkflowDefinition workflow in package.Workflows)
        {
            errors.AddRange(_workflowValidator.Validate(workflow).Errors);
        }

        foreach (WatchDefinition watch in package.Watches)
        {
            errors.AddRange(_watchValidator.Validate(watch).Errors);
        }

        AddDuplicateIdErrors(package, errors);
        AddMissingWorkflowReferenceErrors(package, errors);

        return ConfigurationValidationResult.FromErrors(errors);
    }

    private static void AddDuplicateIdErrors(
        ConfigurationPackage package,
        List<ConfigurationValidationError> errors)
    {
        foreach (WatchId duplicate in FindDuplicates(package.Watches.Select(watch => watch.Id)))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.PackageWatchIdDuplicated,
                "Watch identifiers must be unique within a configuration package.",
                duplicate.ToString()));
        }

        foreach (WorkflowId duplicate in FindDuplicates(package.Workflows.Select(workflow => workflow.Id)))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.PackageWorkflowIdDuplicated,
                "Workflow identifiers must be unique within a configuration package.",
                duplicate.ToString()));
        }

        IEnumerable<WorkflowActionId> actionIds = package.Workflows
            .SelectMany(workflow => workflow.Actions)
            .Select(action => action.Id);
        foreach (WorkflowActionId duplicate in FindDuplicates(actionIds))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.PackageWorkflowActionIdDuplicated,
                "Workflow action identifiers must be unique within a configuration package.",
                duplicate.ToString()));
        }
    }

    private static void AddMissingWorkflowReferenceErrors(
        ConfigurationPackage package,
        List<ConfigurationValidationError> errors)
    {
        HashSet<WorkflowId> workflowIds = package.Workflows.Select(workflow => workflow.Id).ToHashSet();

        foreach (WatchDefinition watch in package.Watches)
        {
            if (watch.WorkflowId is { } workflowId && !workflowIds.Contains(workflowId))
            {
                errors.Add(new ConfigurationValidationError(
                    ConfigurationErrorCodes.PackageWatchWorkflowReferenceMissing,
                    "A watch references a workflow that is not present in the configuration package.",
                    watch.Id.ToString()));
            }
        }
    }

    private static IEnumerable<T> FindDuplicates<T>(IEnumerable<T> values)
        => values
            .GroupBy(value => value)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);
}
