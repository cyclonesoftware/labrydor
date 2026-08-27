namespace Labrydor.Application.Configuration;

/// <summary>
/// Transactionally activates the staged configuration.
/// </summary>
/// <remarks>
/// Activation promotes the staged configuration to active in a single atomic step. It refuses to
/// regress to an older version and never destroys the last valid active configuration on failure.
/// </remarks>
public interface IConfigurationActivator
{
    Task<ConfigurationActivationResult> ActivateStagedAsync(CancellationToken cancellationToken);
}
