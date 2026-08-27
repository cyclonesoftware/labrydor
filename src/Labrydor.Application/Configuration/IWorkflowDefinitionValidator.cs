using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Validates a single <see cref="WorkflowDefinition"/>, including its Actions, in isolation.
/// </summary>
public interface IWorkflowDefinitionValidator
{
    ConfigurationValidationResult Validate(WorkflowDefinition definition);
}
