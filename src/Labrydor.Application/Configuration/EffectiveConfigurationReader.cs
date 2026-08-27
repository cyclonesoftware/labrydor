namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IEffectiveConfigurationReader"/> that resolves the active local configuration.
/// </summary>
public sealed class EffectiveConfigurationReader : IEffectiveConfigurationReader
{
    private readonly IConfigurationSource _source;
    private readonly IManagementAuthorityProvider _authorityProvider;

    public EffectiveConfigurationReader(
        IConfigurationSource source,
        IManagementAuthorityProvider authorityProvider)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _authorityProvider = authorityProvider ?? throw new ArgumentNullException(nameof(authorityProvider));
    }

    public async Task<EffectiveConfiguration> ReadAsync(CancellationToken cancellationToken)
    {
        ActiveConfiguration? active = await _source.GetActiveConfigurationAsync(cancellationToken)
            .ConfigureAwait(false);

        if (active is null)
        {
            return EffectiveConfiguration.None(_authorityProvider.Authority);
        }

        return new EffectiveConfiguration(
            _authorityProvider.Authority,
            active.Version,
            active.Package.Watches,
            active.Package.Workflows);
    }
}
