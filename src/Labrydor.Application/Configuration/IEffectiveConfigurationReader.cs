namespace Labrydor.Application.Configuration;

/// <summary>
/// Reads the effective configuration an Agent is currently operating under.
/// </summary>
public interface IEffectiveConfigurationReader
{
    Task<EffectiveConfiguration> ReadAsync(CancellationToken cancellationToken);
}
