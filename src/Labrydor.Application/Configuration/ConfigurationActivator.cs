using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IConfigurationActivator"/> that promotes staged configuration atomically.
/// </summary>
public sealed class ConfigurationActivator : IConfigurationActivator
{
    private readonly IConfigurationSource _source;
    private readonly IClock _clock;

    public ConfigurationActivator(IConfigurationSource source, IClock clock)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<ConfigurationActivationResult> ActivateStagedAsync(CancellationToken cancellationToken)
    {
        StagedConfiguration? staged = await _source.GetStagedConfigurationAsync(cancellationToken)
            .ConfigureAwait(false);
        if (staged is null)
        {
            return ConfigurationActivationResult.Failure("There is no staged configuration to activate.");
        }

        ActiveConfiguration? active = await _source.GetActiveConfigurationAsync(cancellationToken)
            .ConfigureAwait(false);
        if (active is { } current && staged.Version <= current.Version)
        {
            // Refuse to activate a package that is not newer than the active configuration. The staged
            // package is left in place and the active configuration is preserved unchanged.
            return ConfigurationActivationResult.Failure(
                $"Staged configuration version {staged.Version} does not supersede active version {current.Version}.");
        }

        ActiveConfiguration activated = await _source
            .PromoteStagedConfigurationAsync(staged, _clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);
        return ConfigurationActivationResult.Success(activated);
    }
}
