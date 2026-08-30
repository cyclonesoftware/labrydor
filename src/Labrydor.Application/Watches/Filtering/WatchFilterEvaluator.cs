using System.Text.RegularExpressions;
using Labrydor.Domain.Watches.Filtering;

namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// Default filter evaluator. Ordering is explicit and safe:
/// <list type="number">
/// <item><description>If any exclude filter matches, the candidate is excluded.</description></item>
/// <item><description>Otherwise, if include filters exist, the candidate must match at least one.</description></item>
/// <item><description>With no include filters, anything not excluded is included.</description></item>
/// </list>
/// A filter that cannot be evaluated (a regex timeout) yields an <see cref="WatchFilterOutcome.Error"/>
/// decision rather than being treated as a non-match, so the event is never silently dropped.
/// </summary>
public sealed class WatchFilterEvaluator : IWatchFilterEvaluator
{
    private readonly WatchFilterOptions _options;

    public WatchFilterEvaluator(WatchFilterOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public WatchFilterDecision Evaluate(
        IReadOnlyList<WatchFilter> filters,
        WatchFilterCandidate candidate,
        DateTimeOffset evaluationTimeUtc)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(candidate);

        if (filters.Count == 0)
        {
            return WatchFilterDecision.Included("No filters configured.");
        }

        foreach (WatchFilter filter in filters)
        {
            if (filter.Effect != WatchFilterEffect.Exclude)
            {
                continue;
            }

            MatchResult match = Match(filter, candidate, evaluationTimeUtc);

            if (match.Error is not null)
            {
                return WatchFilterDecision.Error($"Exclude filter ({filter.Kind}) failed: {match.Error}");
            }

            if (match.Matched)
            {
                return WatchFilterDecision.Excluded($"Excluded by {Describe(filter)}.");
            }
        }

        bool hasIncludeFilter = false;
        string? firstIncludeError = null;

        foreach (WatchFilter filter in filters)
        {
            if (filter.Effect != WatchFilterEffect.Include)
            {
                continue;
            }

            hasIncludeFilter = true;
            MatchResult match = Match(filter, candidate, evaluationTimeUtc);

            if (match.Error is not null)
            {
                firstIncludeError ??= $"Include filter ({filter.Kind}) failed: {match.Error}";
                continue;
            }

            if (match.Matched)
            {
                return WatchFilterDecision.Included($"Included by {Describe(filter)}.");
            }
        }

        if (!hasIncludeFilter)
        {
            return WatchFilterDecision.Included("No exclude filter matched.");
        }

        if (firstIncludeError is not null)
        {
            return WatchFilterDecision.Error(firstIncludeError);
        }

        return WatchFilterDecision.Excluded("No include filter matched.");
    }

    private MatchResult Match(WatchFilter filter, WatchFilterCandidate candidate, DateTimeOffset now)
        => filter.Kind switch
        {
            WatchFilterKind.NameWildcard => Wildcard(filter.Pattern, candidate.FileName),
            WatchFilterKind.PathWildcard => Wildcard(filter.Pattern, candidate.RelativePath),
            WatchFilterKind.Extension => MatchResult.Of(MatchesExtension(filter.Pattern, candidate.Extension)),
            WatchFilterKind.Regex => MatchRegex(filter.Pattern, candidate.RelativePath),
            WatchFilterKind.SizeBytes => Numeric(candidate.Length, filter.Comparison, filter.Threshold),
            WatchFilterKind.AgeSeconds => Numeric(AgeSeconds(candidate.LastWriteTimeUtc, now), filter.Comparison, filter.Threshold),
            WatchFilterKind.ModifiedAfter => MatchResult.Of(candidate.LastWriteTimeUtc is { } written
                && filter.TimestampUtc is { } after && written >= after),
            WatchFilterKind.ModifiedBefore => MatchResult.Of(candidate.LastWriteTimeUtc is { } written
                && filter.TimestampUtc is { } before && written <= before),
            WatchFilterKind.Attribute => MatchResult.Of(MatchesAttribute(candidate.Attributes, filter.Attribute)),
            _ => MatchResult.NoMatch
        };

    private static MatchResult Wildcard(string? pattern, string value)
        => string.IsNullOrEmpty(pattern)
            ? MatchResult.NoMatch
            : MatchResult.Of(GlobMatcher.IsMatch(pattern, value));

    private static bool MatchesExtension(string? pattern, string extension)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        string normalizedPattern = pattern.TrimStart('.');
        return string.Equals(normalizedPattern, extension, StringComparison.OrdinalIgnoreCase);
    }

    private MatchResult MatchRegex(string? pattern, string value)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return MatchResult.NoMatch;
        }

        try
        {
            bool matched = Regex.IsMatch(
                value,
                pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                _options.RegexMatchTimeout);
            return MatchResult.Of(matched);
        }
        catch (RegexMatchTimeoutException)
        {
            return MatchResult.Faulted($"regex match timed out after {_options.RegexMatchTimeout.TotalMilliseconds:0}ms");
        }
        catch (ArgumentException exception)
        {
            return MatchResult.Faulted($"regex is invalid: {exception.Message}");
        }
    }

    private static MatchResult Numeric(long? value, WatchFilterComparison? comparison, long? threshold)
    {
        if (value is null || comparison is null || threshold is null)
        {
            return MatchResult.NoMatch;
        }

        bool matched = comparison switch
        {
            WatchFilterComparison.LessThan => value < threshold,
            WatchFilterComparison.LessThanOrEqual => value <= threshold,
            WatchFilterComparison.GreaterThan => value > threshold,
            WatchFilterComparison.GreaterThanOrEqual => value >= threshold,
            WatchFilterComparison.EqualTo => value == threshold,
            _ => false
        };

        return MatchResult.Of(matched);
    }

    private static long? AgeSeconds(DateTimeOffset? lastWriteUtc, DateTimeOffset now)
        => lastWriteUtc is { } written ? (long)Math.Max(0, (now - written).TotalSeconds) : null;

    private static bool MatchesAttribute(WatchFileAttributes? attributes, WatchFileAttributes? required)
        => attributes is { } present
            && required is { } flag
            && flag != WatchFileAttributes.None
            && (present & flag) == flag;

    private static string Describe(WatchFilter filter)
        => filter.Kind switch
        {
            WatchFilterKind.NameWildcard or WatchFilterKind.PathWildcard or WatchFilterKind.Extension or WatchFilterKind.Regex
                => $"{filter.Kind} '{filter.Pattern}'",
            WatchFilterKind.SizeBytes => $"SizeBytes {filter.Comparison} {filter.Threshold}",
            WatchFilterKind.AgeSeconds => $"AgeSeconds {filter.Comparison} {filter.Threshold}",
            WatchFilterKind.ModifiedAfter => $"ModifiedAfter {filter.TimestampUtc:O}",
            WatchFilterKind.ModifiedBefore => $"ModifiedBefore {filter.TimestampUtc:O}",
            WatchFilterKind.Attribute => $"Attribute {filter.Attribute}",
            _ => filter.Kind.ToString()
        };

    private readonly record struct MatchResult(bool Matched, string? Error)
    {
        public static readonly MatchResult NoMatch = new(false, null);

        public static MatchResult Of(bool matched) => new(matched, null);

        public static MatchResult Faulted(string error) => new(false, error);
    }
}
