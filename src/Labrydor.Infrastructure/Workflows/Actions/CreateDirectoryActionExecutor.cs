using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Creates a directory named by the <c>path</c> parameter, confined to the watch root. Creating an
/// existing directory is an idempotent success.
/// </summary>
public sealed class CreateDirectoryActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.CreateDirectory;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context)
    {
        string? path = FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.Path);
        if (string.IsNullOrWhiteSpace(path))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.InvalidParameters, "A 'path' parameter is required.");
        }

        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, path, out string target) is { } pathError)
        {
            return pathError;
        }

        try
        {
            using ActionFileSystem fileSystem = new();
            if (fileSystem.DirectoryExists(target))
            {
                return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped, $"Directory '{target}' already exists.");
            }

            fileSystem.CreateDirectory(target);
            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.DirectoryCreated, $"Created '{target}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
