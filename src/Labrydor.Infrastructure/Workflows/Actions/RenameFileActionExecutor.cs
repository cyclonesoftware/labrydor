using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Renames the source file in place using the <c>newName</c> parameter, which must be a bare file name
/// (no directory separators), so a rename cannot relocate the file outside its directory or the root.
/// </summary>
public sealed class RenameFileActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.RenameFile;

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

        string? newName = FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.NewName);
        if (string.IsNullOrWhiteSpace(newName))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.InvalidParameters, "A 'newName' parameter is required.");
        }

        if (newName.Contains('\\', StringComparison.Ordinal)
            || newName.Contains('/', StringComparison.Ordinal)
            || newName.Contains("..", StringComparison.Ordinal))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.PathNotAllowed,
                "'newName' must be a bare file name without path separators.");
        }

        string directory = Path.GetDirectoryName(source)!;
        if (FilesystemActionSupport.ResolveWithinRoot(directory, newName, out string destination) is { } destError)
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
                        FilesystemActionResultCodes.AlreadyRenamed,
                        $"Source is absent and renamed target '{destination}' exists for replay token '{context.AttemptToken}'.");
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
                            $"A file named '{newName}' already exists.");
                    case OverwritePolicy.Skip:
                        return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped,
                            $"A file named '{newName}' already exists; skipped.");
                }
            }

            fileSystem.MoveFile(source, destination, overwrite: policy == OverwritePolicy.Overwrite);
            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Renamed, $"Renamed to '{destination}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
