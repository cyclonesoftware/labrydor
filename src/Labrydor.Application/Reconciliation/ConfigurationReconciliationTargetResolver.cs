using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Resolves reconciliation targets from the effective configuration, so a watch's root path comes
/// from the same authoritative configuration the Agent monitors. Scan bounds come from
/// <see cref="ReconciliationOptions"/>.
/// </summary>
public sealed class ConfigurationReconciliationTargetResolver : IReconciliationTargetResolver
{
    private readonly IEffectiveConfigurationReader _configurationReader;
    private readonly ReconciliationOptions _options;

    public ConfigurationReconciliationTargetResolver(
        IEffectiveConfigurationReader configurationReader,
        ReconciliationOptions options)
    {
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<ReconciliationTarget?> ResolveAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        EffectiveConfiguration configuration = await _configurationReader
            .ReadAsync(cancellationToken)
            .ConfigureAwait(false);

        WatchDefinition? watch = configuration.Watches.FirstOrDefault(candidate => candidate.Id == watchId);

        if (watch is null)
        {
            return null;
        }

        return new ReconciliationTarget(
            watch.Id,
            watch.RootPath,
            _options.Recursive,
            _options.MaxEntries);
    }
}
