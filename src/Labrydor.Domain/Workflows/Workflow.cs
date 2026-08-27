using Labrydor.Domain.Common;

namespace Labrydor.Domain.Workflows;

public sealed class Workflow
{
    private readonly List<WorkflowAction> _actions;

    private Workflow(WorkflowId id, string name, IEnumerable<WorkflowAction> actions)
    {
        Id = id;
        Name = Guard.NotBlank(name, nameof(name));
        _actions = actions.OrderBy(action => action.Order).ToList();

        if (_actions.Count == 0)
        {
            throw new DomainValidationException("A workflow must include at least one action.");
        }

        if (_actions.Select(action => action.Order).Distinct().Count() != _actions.Count)
        {
            throw new DomainValidationException("Workflow action order values must be unique.");
        }
    }

    public WorkflowId Id { get; }

    public string Name { get; }

    public IReadOnlyList<WorkflowAction> Actions => _actions;

    public static Workflow Create(string name, IEnumerable<WorkflowAction> actions)
        => new(WorkflowId.New(), name, actions);
}
