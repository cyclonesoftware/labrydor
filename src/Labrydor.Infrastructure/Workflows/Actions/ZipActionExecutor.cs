using System.IO.Compression;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Archives a directory (the <c>sourceDirectory</c> under the watch root, defaulting to the watch root)
/// into a zip file placed in the action's <c>destinationDirectory</c>. Both paths are confined.
/// </summary>
public sealed class ZipActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.Zip;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context)
    {
        string sourceRelative = FilesystemActionParameters.Get(context.Action, FilesystemActionParameters.SourceDirectory) ?? ".";
        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, sourceRelative, out string sourceDirectory) is { } sourceError)
        {
            return sourceError;
        }

        if (!Directory.Exists(sourceDirectory))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.SourceMissing, $"Source directory '{sourceDirectory}' does not exist.");
        }

        string archiveName = FilesystemActionParameters.Get(context.Action, FilesystemActionParameters.ArchiveName)
            ?? new DirectoryInfo(sourceDirectory).Name + ".zip";

        if (FilesystemActionSupport.ResolveDestinationFile(context, archiveName, out string archivePath, out _) is { } destError)
        {
            return destError;
        }

        OverwritePolicy policy = FilesystemActionParameters.OverwritePolicy(context.Action);

        try
        {
            if (File.Exists(archivePath))
            {
                switch (policy)
                {
                    case OverwritePolicy.Fail:
                        return WorkflowActionResult.Permanent(FilesystemActionResultCodes.DestinationExists, $"Archive '{archivePath}' already exists.");
                    case OverwritePolicy.Skip:
                        return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped, $"Archive '{archivePath}' already exists; skipped.");
                    case OverwritePolicy.Overwrite:
                        File.Delete(archivePath);
                        break;
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
            ZipFile.CreateFromDirectory(sourceDirectory, archivePath);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Archived, $"Archived to '{archivePath}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
