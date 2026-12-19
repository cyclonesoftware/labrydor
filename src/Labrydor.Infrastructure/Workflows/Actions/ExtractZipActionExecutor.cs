using System.IO.Compression;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Extracts a zip archive (the triggering file by default, confined to the watch root) into the action's
/// <c>destinationDirectory</c>. Every entry's target path is re-confined to the destination, so a crafted
/// entry name (zip slip) cannot write outside it. Honors the overwrite policy per entry.
/// </summary>
public sealed class ExtractZipActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.ExtractZip;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context, cancellationToken), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        if (FilesystemActionSupport.ResolveSourceFile(context, out string archivePath) is { } sourceError)
        {
            return sourceError;
        }

        string? destinationDirectory = FilesystemActionSupport.GetPathParameter(context, FilesystemActionParameters.DestinationDirectory);
        if (string.IsNullOrWhiteSpace(destinationDirectory) || !Path.IsPathRooted(destinationDirectory))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.InvalidParameters, "An absolute 'destinationDirectory' parameter is required.");
        }

        OverwritePolicy policy = FilesystemActionParameters.OverwritePolicy(context.Action);
        try
        {
            string completionMarker = Path.Combine(destinationDirectory,
                FilesystemActionSupport.AttemptFileName(context.AttemptToken, "complete"));
            using ActionFileSystem fileSystem = new();
            using FileStream archiveInput = fileSystem.OpenRead(archivePath);
            fileSystem.CreateDirectory(destinationDirectory);
            if (context.IsCrashReplay && fileSystem.FileExists(completionMarker))
            {
                return WorkflowActionResult.Succeeded(
                    FilesystemActionResultCodes.AlreadyExtracted,
                    $"Archive extraction is already complete for replay token '{context.AttemptToken}'.");
            }

            using ZipArchive archive = new(archiveInput, ZipArchiveMode.Read);

            int extracted = 0;

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Re-confine every entry to the destination root: this is the zip-slip guard.
                if (FilesystemActionSupport.ResolveWithinRoot(destinationDirectory, entry.FullName, out string target) is not null)
                {
                    return WorkflowActionResult.Permanent(FilesystemActionResultCodes.PathNotAllowed,
                        $"Archive entry '{entry.FullName}' resolves outside the destination.");
                }

                bool isDirectoryEntry = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
                if (isDirectoryEntry || string.IsNullOrEmpty(entry.Name))
                {
                    fileSystem.CreateDirectory(target);
                    continue;
                }

                fileSystem.CreateDirectory(Path.GetDirectoryName(target)!);

                if (fileSystem.FileExists(target))
                {
                    if (policy == OverwritePolicy.Fail && !context.IsCrashReplay)
                    {
                        return WorkflowActionResult.Permanent(FilesystemActionResultCodes.DestinationExists,
                            $"Destination '{target}' already exists.");
                    }

                    if (policy == OverwritePolicy.Skip)
                    {
                        continue;
                    }
                }

                string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (Stream input = entry.Open())
                    using (FileStream output = fileSystem.CreateNew(temporary))
                    {
                        FilesystemActionSupport.CopyStream(input, output, cancellationToken);
                        output.Flush(flushToDisk: true);
                    }
                    fileSystem.MoveFile(temporary, target,
                        overwrite: context.IsCrashReplay || policy == OverwritePolicy.Overwrite);
                }
                finally { fileSystem.DeleteFile(temporary); }
                extracted++;
            }

            fileSystem.WriteAllText(completionMarker, context.AttemptToken);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Extracted, $"Extracted {extracted} entries to '{destinationDirectory}'.");
        }
        catch (InvalidDataException exception)
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.IoError, $"Archive is not valid: {exception.Message}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
