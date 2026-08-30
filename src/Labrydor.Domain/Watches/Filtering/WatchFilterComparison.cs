namespace Labrydor.Domain.Watches.Filtering;

/// <summary>
/// Numeric comparison used by the size and age filter kinds.
/// </summary>
public enum WatchFilterComparison
{
    LessThan = 1,
    LessThanOrEqual = 2,
    GreaterThan = 3,
    GreaterThanOrEqual = 4,
    EqualTo = 5
}
