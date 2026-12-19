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
        if (FilesystemActionSupport.ResolveWithinRoot(
                context.WatchRootPath,
                FilesystemActionSupport.SourceCandidate(context),
                out string source) is { } sourcePathError)
        {
            return sourcePathError;
        }

        if (FilesystemActionSupport.ResolveDestinationFile(context, Path.GetFileName(source), out string destination, out _) is { } destError)
        {
            return destError;
        }

        OverwritePolicy policy = FilesystemActionParameters.OverwritePolicy(context.Action);

        try
        {
            using ActionFileSystem fileSystem = new();
            if (!fileSystem.FileExists(source))
            {
                if (context.IsCrashReplay && fileSystem.FileExists(destination))
                {
                    return WorkflowActionResult.Succeeded(
                        FilesystemActionResultCodes.AlreadyMoved,
                        $"Source is absent and destination '{destination}' exists for replay token '{context.AttemptToken}'; the move is already complete.");
                }

                return WorkflowActionResult.Permanent(
                    FilesystemActionResultCodes.SourceMissing,
                    $"Source file '{source}' does not exist.");
            }

            if (FilesystemActionSupport.BlockIfReparse(source) is { } reparseError)
            {
                return reparseError;
            }

            if (fileSystem.FileExists(destination))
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

            fileSystem.CreateDirectory(Path.GetDirectoryName(destination)!);
            fileSystem.MoveFile(source, destination, overwrite: policy == OverwritePolicy.Overwrite);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Moved, $"Moved to '{destination}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
