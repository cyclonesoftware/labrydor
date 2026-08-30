namespace Labrydor.Domain.Watches.Filtering;

/// <summary>
/// The dimension a <see cref="WatchFilter"/> matches on. Name/extension/path/regex match the event
/// path; size/age/timestamp/attribute match file metadata and only apply when that metadata is known.
/// </summary>
public enum WatchFilterKind
{
    /// <summary>Glob (`*`/`?`) match against the file or directory name only.</summary>
    NameWildcard = 1,

    /// <summary>Case-insensitive match of the file extension (with or without a leading dot).</summary>
    Extension = 2,

    /// <summary>Glob (`*`/`?`) match against the path relative to the watch root.</summary>
    PathWildcard = 3,

    /// <summary>Regular-expression match against the path relative to the watch root, with a match timeout.</summary>
    Regex = 4,

    /// <summary>Compares the file size in bytes against a threshold using <see cref="WatchFilterComparison"/>.</summary>
    SizeBytes = 5,

    /// <summary>Compares the file age in seconds (relative to evaluation time) against a threshold.</summary>
    AgeSeconds = 6,

    /// <summary>Matches when the last write time is at or after the configured timestamp.</summary>
    ModifiedAfter = 7,

    /// <summary>Matches when the last write time is at or before the configured timestamp.</summary>
    ModifiedBefore = 8,

    /// <summary>Matches when the file carries the configured attribute flag.</summary>
    Attribute = 9
}
