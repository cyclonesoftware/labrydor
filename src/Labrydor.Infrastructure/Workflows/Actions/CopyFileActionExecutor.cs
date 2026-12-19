using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Copies the source file (the triggering file by default) into the action's <c>destinationDirectory</c>.
/// The source is confined to the watch root and the destination to the configured directory, so neither
/// path can escape unexpectedly. Honors the overwrite policy.
/// </summary>
public sealed class CopyFileActionExecutor : IWorkflowActionExecutor
{
    public WorkflowActionKind Kind => WorkflowActionKind.CopyFile;

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
        => Task.Run(() => Run(context, cancellationToken), cancellationToken);

    private static WorkflowActionResult Run(WorkflowActionContext context, CancellationToken cancellationToken)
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
            using ActionFileSystem fileSystem = new();
            // Opening the source here validates/pins all ancestors before any destination effect.
            using FileStream input = fileSystem.OpenRead(source);
            if (fileSystem.FileExists(destination))
            {
                if (context.IsCrashReplay && FilesystemActionSupport.FilesHaveSameContent(fileSystem, source, destination))
                {
                    return WorkflowActionResult.Succeeded(
                        FilesystemActionResultCodes.AlreadyCopied,
                        $"Destination '{destination}' already contains the completed copy for attempt token '{context.AttemptToken}'.");
                }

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
            string temporary = FilesystemActionSupport.StagingPath(destination, context.AttemptToken);
            fileSystem.DeleteFile(temporary);
            using (FileStream output = fileSystem.CreateNew(temporary))
            {
                FilesystemActionSupport.CopyStream(input, output, cancellationToken);
                output.Flush(flushToDisk: true);
            }
            fileSystem.MoveFile(temporary, destination, overwrite: policy == OverwritePolicy.Overwrite);

            return WorkflowActionResult.Succeeded(FilesystemActionResultCodes.Copied, $"Copied to '{destination}'.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return FilesystemActionSupport.MapException(exception);
        }
    }
}
