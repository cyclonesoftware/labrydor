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
        => Task.Run(() => Run(context, cancellationToken), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        string sourceRelative = FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.SourceDirectory) ?? ".";
        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, sourceRelative, out string sourceDirectory) is { } sourceError)
        {
            return sourceError;
        }

        string archiveName = FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.ArchiveName)
            ?? new DirectoryInfo(sourceDirectory).Name + ".zip";

        if (FilesystemActionSupport.ResolveDestinationFile(context, archiveName, out string archivePath, out _) is { } destError)
        {
            return destError;
        }

        OverwritePolicy policy = FilesystemActionParameters.OverwritePolicy(context.Action);

        try
        {
            using ActionFileSystem fileSystem = new();
            if (!fileSystem.DirectoryExists(sourceDirectory))
            {
                return WorkflowActionResult.Permanent(FilesystemActionResultCodes.SourceMissing, $"Source directory '{sourceDirectory}' does not exist.");
            }
            if (SafePathResolver.TryResolveWithinRoot(sourceDirectory, archivePath, out _, out _))
            {
                return WorkflowActionResult.Permanent(FilesystemActionResultCodes.PathNotAllowed, "Archive destination must be outside its source tree.");
            }
            if (fileSystem.FileExists(archivePath))
            {
                if (context.IsCrashReplay)
                {
                    return WorkflowActionResult.Succeeded(
                        FilesystemActionResultCodes.AlreadyArchived,
                        $"Archive '{archivePath}' already exists for replay token '{context.AttemptToken}'.");
                }

                switch (policy)
                {
                    case OverwritePolicy.Fail:
                        return WorkflowActionResult.Permanent(FilesystemActionResultCodes.DestinationExists, $"Archive '{archivePath}' already exists.");
                    case OverwritePolicy.Skip:
                        return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Skipped, $"Archive '{archivePath}' already exists; skipped.");
                }
            }

            fileSystem.CreateDirectory(Path.GetDirectoryName(archivePath)!);
            string temporary = FilesystemActionSupport.StagingPath(archivePath, context.AttemptToken);
            fileSystem.DeleteFile(temporary);
            using (FileStream output = fileSystem.CreateNew(temporary))
            {
                using (ZipArchive archive = new(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    AddDirectory(fileSystem, archive, sourceDirectory, sourceDirectory, cancellationToken);
                }
                output.Flush(flushToDisk: true);
            }
            fileSystem.MoveFile(temporary, archivePath, overwrite: policy == OverwritePolicy.Overwrite);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Archived, $"Archived to '{archivePath}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }

    private static void AddDirectory(ActionFileSystem fileSystem, ZipArchive archive, string root,
        string directory, CancellationToken cancellationToken)
    {
        foreach (string name in fileSystem.EnumerateNames(directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string child = Path.Combine(directory, name);
            string entryName = Path.GetRelativePath(root, child).Replace('\\', '/');
            if (fileSystem.DirectoryExists(child))
            {
                archive.CreateEntry(entryName + "/");
                AddDirectory(fileSystem, archive, root, child, cancellationToken);
            }
            else
            {
                using FileStream input = fileSystem.OpenRead(child);
                using Stream entry = archive.CreateEntry(entryName).Open();
                FilesystemActionSupport.CopyStream(input, entry, cancellationToken);
            }
        }
    }
}
