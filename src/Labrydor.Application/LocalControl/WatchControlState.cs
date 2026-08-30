using Labrydor.Domain.Watches;

namespace Labrydor.Application.LocalControl;

/// <summary>The local runtime control state for a watch: whether an operator has paused it.</summary>
public sealed record WatchControlState(WatchId WatchId, bool Paused, DateTimeOffset UpdatedAtUtc);
