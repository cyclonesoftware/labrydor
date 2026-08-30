using Labrydor.Domain.Watches.Filtering;

namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// The normalized subject a set of filters is evaluated against. Path fields are always present;
/// metadata fields are optional because they are not always known (for example a deleted file), and
/// metadata-based filters simply do not match when their input is unavailable.
/// </summary>
public sealed record WatchFilterCandidate(
    string FileName,
    string RelativePath,
    string Extension,
    long? Length,
    DateTimeOffset? LastWriteTimeUtc,
    WatchFileAttributes? Attributes)
{
    /// <summary>
    /// Builds a candidate from a watch root and full path, deriving the name, relative path, and
    /// extension through <see cref="FilterPathNormalizer"/>.
    /// </summary>
    public static WatchFilterCandidate Create(
        string rootPath,
        string fullPath,
        long? length = null,
        DateTimeOffset? lastWriteTimeUtc = null,
        WatchFileAttributes? attributes = null)
        => new(
            FilterPathNormalizer.GetName(fullPath),
            FilterPathNormalizer.GetRelativePath(rootPath, fullPath),
            FilterPathNormalizer.GetExtension(fullPath),
            length,
            lastWriteTimeUtc,
            attributes);
}
