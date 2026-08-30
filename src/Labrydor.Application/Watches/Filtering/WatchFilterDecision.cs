namespace Labrydor.Application.Watches.Filtering;

/// <summary>The result of evaluating a candidate against a watch's filters.</summary>
public enum WatchFilterOutcome
{
    /// <summary>The event passed filtering and is eligible for downstream processing.</summary>
    Included = 1,

    /// <summary>The event was rejected by filtering. This is a normal, visible outcome, not an error.</summary>
    Excluded = 2,

    /// <summary>A filter could not be evaluated (for example a regex timeout). The event must not be
    /// silently dropped; the caller decides how to surface the failure.</summary>
    Error = 3
}

/// <summary>
/// A structured, visible filtering decision. <see cref="Reason"/> always explains the outcome so an
/// excluded or errored event can be diagnosed rather than disappearing.
/// </summary>
public sealed record WatchFilterDecision(WatchFilterOutcome Outcome, string Reason)
{
    public bool IsIncluded => Outcome == WatchFilterOutcome.Included;

    public static WatchFilterDecision Included(string reason)
        => new(WatchFilterOutcome.Included, reason);

    public static WatchFilterDecision Excluded(string reason)
        => new(WatchFilterOutcome.Excluded, reason);

    public static WatchFilterDecision Error(string reason)
        => new(WatchFilterOutcome.Error, reason);
}
