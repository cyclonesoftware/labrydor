using Labrydor.Domain.Watches.Filtering;

namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// Evaluates a candidate against an ordered set of watch filters and returns a structured, visible
/// decision. Exclude filters take precedence; when include filters are present the candidate must
/// match at least one to be admitted.
/// </summary>
public interface IWatchFilterEvaluator
{
    WatchFilterDecision Evaluate(
        IReadOnlyList<WatchFilter> filters,
        WatchFilterCandidate candidate,
        DateTimeOffset evaluationTimeUtc);
}
