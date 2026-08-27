using Labrydor.Domain.Common;
using Labrydor.Domain.Workflows;

namespace Labrydor.Domain.Tests.Workflows;

public sealed class WorkflowTests
{
    [Fact]
    public void CreateSortsActionsByOrder()
    {
        WorkflowAction second = WorkflowAction.Create(2, "Archive", WorkflowActionKind.CopyFile);
        WorkflowAction first = WorkflowAction.Create(1, "Import", WorkflowActionKind.ExecuteProcess);

        Workflow workflow = Workflow.Create("ERP Import", new[] { second, first });

        Assert.Equal(new[] { "Import", "Archive" }, workflow.Actions.Select(action => action.Name));
    }

    [Fact]
    public void CreateRejectsDuplicateActionOrder()
    {
        WorkflowAction first = WorkflowAction.Create(1, "Import", WorkflowActionKind.ExecuteProcess);
        WorkflowAction duplicate = WorkflowAction.Create(1, "Archive", WorkflowActionKind.CopyFile);

        Assert.Throws<DomainValidationException>(() => Workflow.Create("ERP Import", new[] { first, duplicate }));
    }
}
