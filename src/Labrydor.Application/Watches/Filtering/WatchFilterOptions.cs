namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// Tuning for filter evaluation. The regex match timeout is the safety valve that keeps a pathological
/// pattern or input from hanging a worker thread.
/// </summary>
public sealed record WatchFilterOptions
{
    public TimeSpan RegexMatchTimeout { get; init; } = TimeSpan.FromSeconds(1);
}
