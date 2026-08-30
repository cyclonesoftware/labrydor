using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows.Actions;

/// <summary>
/// Resolves the executor for a given action kind. Registering two executors for the same kind is a
/// configuration error and fails fast; a kind with no executor resolves to <see langword="null"/> so
/// the engine can record a structured failure instead of throwing.
/// </summary>
public sealed class WorkflowActionExecutorRegistry
{
    private readonly IReadOnlyDictionary<WorkflowActionKind, IWorkflowActionExecutor> _executors;

    public WorkflowActionExecutorRegistry(IEnumerable<IWorkflowActionExecutor> executors)
    {
        ArgumentNullException.ThrowIfNull(executors);

        Dictionary<WorkflowActionKind, IWorkflowActionExecutor> map = new();

        foreach (IWorkflowActionExecutor executor in executors)
        {
            if (!map.TryAdd(executor.Kind, executor))
            {
                throw new InvalidOperationException(
                    $"More than one workflow action executor is registered for kind '{executor.Kind}'.");
            }
        }

        _executors = map;
    }

    public IWorkflowActionExecutor? Resolve(WorkflowActionKind kind)
        => _executors.TryGetValue(kind, out IWorkflowActionExecutor? executor) ? executor : null;
}
