using Labrydor.Application.Workflows.Actions;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>Shared helpers for the filesystem action executors: path confinement and error mapping.</summary>
internal static class FilesystemActionSupport
{
    public static string AttemptFileName(string token, string suffix)
    {
        if (token.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            throw new UnsafeFilesystemPathException("An action attempt token must be a safe filename component.");
        }
        return $".labrydor-{token}.{suffix}";
    }

    public static string StagingPath(string destination, string token)
        => destination + AttemptFileName(token, "tmp");

    public static void CopyStream(Stream input, Stream output, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[65536];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = input.Read(buffer);
            if (read == 0) { return; }
            output.Write(buffer.AsSpan(0, read));
        }
    }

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
        => GetPathParameter(context, FilesystemActionParameters.Source)
            ?? context.TriggerEvent.Path;

    /// <summary>
    /// Reads a path-valued parameter and expands <c>{event.path}</c>, <c>{event.previousPath}</c> and
    /// <c>{watch.root}</c>. Expansion is plain text substitution with no shell involved; the result still goes
    /// through root confinement and reparse-point checks, so a token cannot widen what an action may touch.
    /// </summary>
    public static string? GetPathParameter(WorkflowActionContext context, string key)
        => FilesystemActionParameters.Get(context.Action, key) is { } value
            ? ProcessActionSupport.ReplaceStructuredTokens(value, context)
            : null;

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

        string? configuredDirectory = GetPathParameter(context, FilesystemActionParameters.DestinationDirectory);
        if (string.IsNullOrWhiteSpace(configuredDirectory) || !Path.IsPathRooted(configuredDirectory))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.InvalidParameters,
                "An absolute 'destinationDirectory' parameter is required.");
        }

        destinationDirectory = configuredDirectory;
        string fileName = GetPathParameter(context, FilesystemActionParameters.DestinationFileName) ?? defaultFileName;

        return ResolveWithinRoot(configuredDirectory, fileName, out destination);
    }

    /// <summary>Maps an unexpected filesystem exception to a structured, retryable result.</summary>
    public static WorkflowActionResult MapException(Exception exception)
        => exception switch
        {
            UnsafeFilesystemPathException => WorkflowActionResult.Permanent(FilesystemActionResultCodes.ReparsePointBlocked, exception.Message),
            UnauthorizedAccessException => WorkflowActionResult.Retryable(FilesystemActionResultCodes.AccessDenied, exception.Message),
            IOException => WorkflowActionResult.Retryable(FilesystemActionResultCodes.IoError, exception.Message),
            _ => WorkflowActionResult.Retryable(FilesystemActionResultCodes.IoError, exception.Message)
        };

    public static bool FilesHaveSameContent(ActionFileSystem fileSystem, string firstPath, string secondPath)
    {
        using FileStream firstStream = fileSystem.OpenRead(firstPath);
        using FileStream secondStream = fileSystem.OpenRead(secondPath);
        if (firstStream.Length != secondStream.Length)
        {
            return false;
        }

        const int bufferSize = 64 * 1024;
        Span<byte> firstBuffer = stackalloc byte[bufferSize];
        Span<byte> secondBuffer = stackalloc byte[bufferSize];

        while (true)
        {
            int firstRead = firstStream.Read(firstBuffer);
            int secondRead = secondStream.Read(secondBuffer);
            if (firstRead != secondRead)
            {
                return false;
            }

            if (firstRead == 0)
            {
                return true;
            }

            if (!firstBuffer[..firstRead].SequenceEqual(secondBuffer[..secondRead]))
            {
                return false;
            }
        }
    }
}
