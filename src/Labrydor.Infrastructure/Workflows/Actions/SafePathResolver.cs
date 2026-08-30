namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Confines filesystem action paths to an allowed root and canonicalizes them so <c>..</c> segments,
/// mixed separators, and absolute-path parameters cannot escape the root. Also exposes a reparse-point
/// (symlink/junction) check so actions can refuse to follow links out of the confined area.
/// </summary>
internal static class SafePathResolver
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// Resolves <paramref name="candidate"/> (relative to <paramref name="rootPath"/>, or absolute) to a
    /// canonical full path and verifies it stays within the root. Returns false with a reason when the
    /// root is blank, the candidate is blank, or the result escapes the root.
    /// </summary>
    public static bool TryResolveWithinRoot(
        string? rootPath,
        string? candidate,
        out string fullPath,
        out string? error)
    {
        fullPath = string.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(rootPath))
        {
            error = "No allowed root is configured for the path.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            error = "The path is empty.";
            return false;
        }

        string rootFull;
        string resolved;

        try
        {
            rootFull = TrimTrailingSeparators(Path.GetFullPath(rootPath));
            resolved = Path.IsPathRooted(candidate)
                ? Path.GetFullPath(candidate)
                : Path.GetFullPath(Path.Combine(rootFull, candidate));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = $"The path is not valid: {exception.Message}";
            return false;
        }

        if (!IsWithinRoot(rootFull, resolved))
        {
            error = "The path resolves outside the allowed root.";
            return false;
        }

        fullPath = resolved;
        return true;
    }

    /// <summary>
    /// True when the path (or its parent, for a not-yet-existing target) is a reparse point such as a
    /// symbolic link or junction. Actions use this to avoid following a link out of the confined root.
    /// </summary>
    public static bool IsReparsePoint(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
            {
                FileAttributes attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }

            string? parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
            {
                FileAttributes attributes = File.GetAttributes(parent);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // If the attributes cannot be read, treat it as suspicious and let the caller block it.
            return true;
        }

        return false;
    }

    private static bool IsWithinRoot(string rootFull, string candidateFull)
    {
        if (candidateFull.Equals(rootFull, PathComparison))
        {
            return true;
        }

        string rootWithSeparator = rootFull + Path.DirectorySeparatorChar;
        return candidateFull.StartsWith(rootWithSeparator, PathComparison);
    }

    private static string TrimTrailingSeparators(string path)
        => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
