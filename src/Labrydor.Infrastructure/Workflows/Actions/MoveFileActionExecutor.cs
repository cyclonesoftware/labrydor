using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Moves the source file into the action's <c>destinationDirectory</c>, with the same confinement and
/// overwrite semantics as the copy action.
/// </summary>
public sealed class MoveFileActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.MoveFile;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context)
    {
        if (FilesystemActionSupport.ResolveSourceFile(context, out string source) is { } sourceError)
        {
            return sourceError;
        }

        if (FilesystemActionSupport.ResolveDestinationFile(context, Path.GetFileName(source), out string destination, out _) is { } destError)
        {
            return destError;
        }

        OverwritePolicy policy = FilesystemActionParameters.OverwritePolicy(context.Action);

        try
        {
            if (File.Exists(destination))
            {
                switch (policy)
                {
                    case OverwritePolicy.Fail:
                        return WorkflowActionResult.Permanent(FilesystemActionResultCodes.DestinationExists,
                            $"Destination '{destination}' already exists.");
                    case OverwritePolicy.Skip:
                        return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped,
                            $"Destination '{destination}' already exists; skipped.");
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(source, destination, overwrite: policy == OverwritePolicy.Overwrite);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Moved, $"Moved to '{destination}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
