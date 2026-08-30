namespace Labrydor.Application.Events;

public sealed record FileReadinessOptions
{
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan StableSizeInterval { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan QuietPeriod { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan MinimumAge { get; init; } = TimeSpan.Zero;

    public bool RequireExclusiveAccess { get; init; }
}
