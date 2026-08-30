namespace Labrydor.PluginSdk.Health;

/// <summary>SDK-neutral health state, ordered from best to worst.</summary>
public enum HealthState
{
    Healthy = 1,
    Degraded = 2,
    Unhealthy = 3,
    Unknown = 4
}

/// <summary>One component's contribution to the local health report.</summary>
public sealed record HealthContribution(
    string Component,
    HealthState State,
    string? Detail = null,
    IReadOnlyDictionary<string, string>? Data = null);

/// <summary>
/// A provider that contributes a health component to the Agent's local health report. Contributors must
/// return quickly and must not throw for an unhealthy result — report it as an unhealthy
/// <see cref="HealthContribution"/> instead.
/// </summary>
public interface IHealthContributor : ILabrydorProvider
{
    Task<HealthContribution> CheckAsync(CancellationToken cancellationToken);
}
