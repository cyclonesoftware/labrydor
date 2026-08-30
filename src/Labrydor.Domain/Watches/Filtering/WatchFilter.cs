namespace Labrydor.Domain.Watches.Filtering;

/// <summary>
/// A single include/exclude filter rule for a watch. Like the other configuration authoring models,
/// this is a stateless value validated by the Application-layer validators rather than throwing during
/// construction, so a whole configuration package can report every problem it contains.
/// </summary>
/// <remarks>
/// Only the fields relevant to <see cref="Kind"/> are used: <see cref="Pattern"/> for the
/// name/extension/path/regex kinds, <see cref="Comparison"/> plus <see cref="Threshold"/> for size and
/// age, <see cref="TimestampUtc"/> for the modified-before/after kinds, and <see cref="Attribute"/> for
/// the attribute kind. The static factories construct the common shapes.
/// </remarks>
public sealed record WatchFilter
{
    public WatchFilter(
        WatchFilterEffect effect,
        WatchFilterKind kind,
        string? pattern = null,
        WatchFilterComparison? comparison = null,
        long? threshold = null,
        DateTimeOffset? timestampUtc = null,
        WatchFileAttributes? attribute = null)
    {
        Effect = effect;
        Kind = kind;
        Pattern = pattern;
        Comparison = comparison;
        Threshold = threshold;
        TimestampUtc = timestampUtc;
        Attribute = attribute;
    }

    public WatchFilterEffect Effect { get; }

    public WatchFilterKind Kind { get; }

    public string? Pattern { get; }

    public WatchFilterComparison? Comparison { get; }

    public long? Threshold { get; }

    public DateTimeOffset? TimestampUtc { get; }

    public WatchFileAttributes? Attribute { get; }

    public static WatchFilter Wildcard(WatchFilterEffect effect, string pattern)
        => new(effect, WatchFilterKind.NameWildcard, pattern: pattern);

    public static WatchFilter PathWildcard(WatchFilterEffect effect, string pattern)
        => new(effect, WatchFilterKind.PathWildcard, pattern: pattern);

    public static WatchFilter Extension(WatchFilterEffect effect, string extension)
        => new(effect, WatchFilterKind.Extension, pattern: extension);

    public static WatchFilter Regex(WatchFilterEffect effect, string pattern)
        => new(effect, WatchFilterKind.Regex, pattern: pattern);

    public static WatchFilter Size(WatchFilterEffect effect, WatchFilterComparison comparison, long bytes)
        => new(effect, WatchFilterKind.SizeBytes, comparison: comparison, threshold: bytes);

    public static WatchFilter Age(WatchFilterEffect effect, WatchFilterComparison comparison, long seconds)
        => new(effect, WatchFilterKind.AgeSeconds, comparison: comparison, threshold: seconds);

    public static WatchFilter ModifiedAfter(WatchFilterEffect effect, DateTimeOffset timestampUtc)
        => new(effect, WatchFilterKind.ModifiedAfter, timestampUtc: timestampUtc);

    public static WatchFilter ModifiedBefore(WatchFilterEffect effect, DateTimeOffset timestampUtc)
        => new(effect, WatchFilterKind.ModifiedBefore, timestampUtc: timestampUtc);

    public static WatchFilter HasAttribute(WatchFilterEffect effect, WatchFileAttributes attribute)
        => new(effect, WatchFilterKind.Attribute, attribute: attribute);
}
