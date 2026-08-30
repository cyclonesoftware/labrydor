using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Executes an administrator-configured executable with structured arguments. Event-derived paths can
/// be passed as argument values without becoming shell script content.
/// </summary>
public sealed class ExecuteProcessActionExecutor : IWorkflowActionExecutor
{
    private readonly ExternalProcessLauncher _launcher;

    public ExecuteProcessActionExecutor()
        : this(new ExternalProcessLauncher())
    {
    }

    internal ExecuteProcessActionExecutor(ExternalProcessLauncher launcher)
    {
        _launcher = launcher;
    }

    public WorkflowActionKind Kind => WorkflowActionKind.ExecuteProcess;

    public async Task<WorkflowActionResult> ExecuteAsync(
        WorkflowActionContext context,
        CancellationToken cancellationToken)
    {
        string? executable = ProcessActionParameters.Get(context.Action, ProcessActionParameters.Executable);
        if (executable is null)
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                "An executable parameter is required.");
        }

        if (ProcessActionSupport.BuildStructuredArguments(context, out IReadOnlyList<string> arguments) is { } argumentError)
        {
            return argumentError;
        }

        if (ProcessActionSupport.BuildCommonRequest(context, executable, arguments, out ExternalProcessLaunchRequest request) is { } requestError)
        {
            return requestError;
        }

        return await ProcessActionSupport
            .RunWithTimeoutAsync(_launcher, request, context, cancellationToken)
            .ConfigureAwait(false);
    }
}
