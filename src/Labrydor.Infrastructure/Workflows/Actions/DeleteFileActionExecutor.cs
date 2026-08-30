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
        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, FilesystemActionSupport.SourceCandidate(context), out string source) is { } pathError)
        {
            return pathError;
        }

        if (FilesystemActionSupport.BlockIfReparse(source) is { } reparseError)
        {
            return reparseError;
        }

        try
        {
            if (!File.Exists(source))
            {
                return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped, $"File '{source}' is already absent.");
            }

            File.Delete(source);
            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Deleted, $"Deleted '{source}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
