using Labrydor.Application.Workflows.Actions;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>Shared helpers for the filesystem action executors: path confinement and error mapping.</summary>
internal static class FilesystemActionSupport
{
    /// <summary>
    /// Resolves <paramref name="candidate"/> within <paramref name="root"/>. On failure returns a
    /// structured <see cref="WorkflowActionResult"/>; on success sets <paramref name="fullPath"/> and
    /// returns <see langword="null"/>.
    /// </summary>
    public static WorkflowActionResult? ResolveWithinRoot(
        string? root,
        string? candidate,
        out string fullPath)
    {
        if (!SafePathResolver.TryResolveWithinRoot(root, candidate, out fullPath, out string? error))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.PathNotAllowed, error);
        }

        return null;
    }

    /// <summary>Blocks the action when the resolved path (or its parent) is a reparse point.</summary>
    public static WorkflowActionResult? BlockIfReparse(string path)
        => SafePathResolver.IsReparsePoint(path)
            ? WorkflowActionResult.Permanent(FilesystemActionResultCodes.ReparsePointBlocked,
                "The path is or is under a reparse point (symbolic link or junction).")
            : null;

    /// <summary>The source path for an action: the explicit "source" parameter, or the trigger event path.</summary>
    public static string SourceCandidate(WorkflowActionContext context)
        => FilesystemActionParameters.Get(context.Action, FilesystemActionParameters.Source)
            ?? context.TriggerEvent.Path;

    /// <summary>
    /// Resolves and validates the source file for an action: confined to the watch root, not a reparse
    /// point, and existing. Returns a structured failure or <see langword="null"/> on success.
    /// </summary>
    public static WorkflowActionResult? ResolveSourceFile(WorkflowActionContext context, out string source)
    {
        WorkflowActionResult? pathError = ResolveWithinRoot(context.WatchRootPath, SourceCandidate(context), out source);
        if (pathError is not null)
        {
            return pathError;
        }

        WorkflowActionResult? reparseError = BlockIfReparse(source);
        if (reparseError is not null)
        {
            return reparseError;
        }

        if (!File.Exists(source))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.SourceMissing, $"Source file '{source}' does not exist.");
        }

        return null;
    }

    /// <summary>
    /// Resolves a destination file inside the action's required <c>destinationDirectory</c>, defaulting
    /// the file name to <paramref name="defaultFileName"/>. The destination is confined to that directory
    /// so a crafted file name cannot escape it.
    /// </summary>
    public static WorkflowActionResult? ResolveDestinationFile(
        WorkflowActionContext context,
        string defaultFileName,
        out string destination,
        out string destinationDirectory)
    {
        destination = string.Empty;
        destinationDirectory = string.Empty;

        string? configuredDirectory = FilesystemActionParameters.Get(context.Action, FilesystemActionParameters.DestinationDirectory);
        if (string.IsNullOrWhiteSpace(configuredDirectory) || !Path.IsPathRooted(configuredDirectory))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.InvalidParameters,
                "An absolute 'destinationDirectory' parameter is required.");
        }

        destinationDirectory = configuredDirectory;
        string fileName = FilesystemActionParameters.Get(context.Action, FilesystemActionParameters.DestinationFileName) ?? defaultFileName;

        return ResolveWithinRoot(configuredDirectory, fileName, out destination);
    }

    /// <summary>Maps an unexpected filesystem exception to a structured, retryable result.</summary>
    public static WorkflowActionResult MapException(Exception exception)
        => exception switch
        {
            UnauthorizedAccessException => WorkflowActionResult.Retryable(FilesystemActionResultCodes.AccessDenied, exception.Message),
            IOException => WorkflowActionResult.Retryable(FilesystemActionResultCodes.IoError, exception.Message),
            _ => WorkflowActionResult.Retryable(FilesystemActionResultCodes.IoError, exception.Message)
        };
}
