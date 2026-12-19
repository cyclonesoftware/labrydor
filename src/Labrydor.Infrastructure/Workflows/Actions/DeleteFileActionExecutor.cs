using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Deletes the source file, confined to the watch root and refusing to follow a reparse point. Deleting
/// an already-absent file is treated as an idempotent success.
/// </summary>
public sealed class DeleteFileActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.DeleteFile;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context)
    {
        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, DeleteCandidate(context), out string source) is { } pathError)
        {
            return pathError;
        }

        if (FilesystemActionSupport.BlockIfReparse(source) is { } reparseError)
        {
            return reparseError;
        }

        try
        {
            using ActionFileSystem fileSystem = new();
            if (!fileSystem.FileExists(source))
            {
                return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped, $"File '{source}' is already absent.");
            }

            fileSystem.DeleteFile(source);
            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Deleted, $"Deleted '{source}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }

    /// <summary>
    /// The file to delete: the "path" parameter the console stores for this action, then a legacy "source"
    /// parameter, then the triggering file. Honoring "path" matters: ignoring it would delete the trigger
    /// instead of the file the administrator named.
    /// </summary>
    private static string DeleteCandidate(WorkflowActionContext context)
        => FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.Path)
            ?? FilesystemActionSupport.SourceCandidate(context);
}
