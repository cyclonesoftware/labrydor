namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>Stable, auditable result codes returned by the filesystem action executors.</summary>
internal static class FilesystemActionResultCodes
{
    public const string Copied = "Copied";
    public const string Moved = "Moved";
    public const string Renamed = "Renamed";
    public const string Deleted = "Deleted";
    public const string DirectoryCreated = "DirectoryCreated";
    public const string Archived = "Archived";
    public const string Extracted = "Extracted";
    public const string AlreadyCopied = "AlreadyCopied";
    public const string AlreadyMoved = "AlreadyMoved";
    public const string AlreadyRenamed = "AlreadyRenamed";
    public const string AlreadyArchived = "AlreadyArchived";
    public const string AlreadyExtracted = "AlreadyExtracted";

    public const string Skipped = "Skipped";
    public const string SourceMissing = "SourceMissing";
    public const string DestinationExists = "DestinationExists";
    public const string InvalidParameters = "InvalidParameters";
    public const string PathNotAllowed = "PathNotAllowed";
    public const string ReparsePointBlocked = "ReparsePointBlocked";
    public const string IoError = "IoError";
    public const string AccessDenied = "AccessDenied";
}
