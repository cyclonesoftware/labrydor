using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IWorkflowDefinitionValidator"/> enforcing structural Workflow and Action invariants.
/// </summary>
public sealed class WorkflowDefinitionValidator : IWorkflowDefinitionValidator
{
    public ConfigurationValidationResult Validate(WorkflowDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        List<ConfigurationValidationError> errors = new();
        string workflowTarget = definition.Id.ToString();

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WorkflowNameRequired,
                "A workflow must have a name.",
                workflowTarget));
        }

        IReadOnlyList<WorkflowActionDefinition> actions = definition.Actions;
        if (actions.Count == 0)
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WorkflowActionsRequired,
                "A workflow must include at least one action.",
                workflowTarget));
            return ConfigurationValidationResult.FromErrors(errors);
        }

        foreach (WorkflowActionDefinition action in actions)
        {
            string actionTarget = action.Id.ToString();

            if (action.Order <= 0)
            {
                errors.Add(new ConfigurationValidationError(
                    ConfigurationErrorCodes.ActionOrderInvalid,
                    "A workflow action order must be greater than zero.",
                    actionTarget));
            }

            if (string.IsNullOrWhiteSpace(action.Name))
            {
                errors.Add(new ConfigurationValidationError(
                    ConfigurationErrorCodes.ActionNameRequired,
                    "A workflow action must have a name.",
                    actionTarget));
            }
        }

        if (actions.Select(action => action.Order).Distinct().Count() != actions.Count)
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WorkflowActionOrderNotUnique,
                "Workflow action order values must be unique.",
                workflowTarget));
        }

        return ConfigurationValidationResult.FromErrors(errors);
    }
}
