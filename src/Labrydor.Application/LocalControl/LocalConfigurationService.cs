using Labrydor.Application.Configuration;
using Labrydor.Application.Security;
using Labrydor.Domain.Configuration;

namespace Labrydor.Application.LocalControl;

/// <summary>
/// The local configuration use case for the single Agent: view effective configuration, validate a
/// package, stage it, and activate the staged package. Staging and activation are audited. This is
/// deliberately scoped to one local Agent — there is no Agent identifier and no remote target.
/// </summary>
public sealed class LocalConfigurationService
{
    private readonly IEffectiveConfigurationReader _configurationReader;
    private readonly IConfigurationPackageValidator _packageValidator;
    private readonly IConfigurationStager _stager;
    private readonly IConfigurationActivator _activator;
    private readonly ILocalAuditWriter _auditWriter;

    public LocalConfigurationService(
        IEffectiveConfigurationReader configurationReader,
        IConfigurationPackageValidator packageValidator,
        IConfigurationStager stager,
        IConfigurationActivator activator,
        ILocalAuditWriter auditWriter)
    {
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _packageValidator = packageValidator ?? throw new ArgumentNullException(nameof(packageValidator));
        _stager = stager ?? throw new ArgumentNullException(nameof(stager));
        _activator = activator ?? throw new ArgumentNullException(nameof(activator));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
    }

    public Task<EffectiveConfiguration> GetEffectiveAsync(CancellationToken cancellationToken)
        => _configurationReader.ReadAsync(cancellationToken);

    public ConfigurationValidationResult Validate(ConfigurationPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return _packageValidator.Validate(package);
    }

    public async Task<ConfigurationStagingResult> StageAsync(
        ConfigurationPackage package,
        string actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        ConfigurationStagingResult result = await _stager.StageAsync(package, cancellationToken).ConfigureAwait(false);

        if (result.Succeeded)
        {
            await _auditWriter
                .RecordAsync(actor, AuditActions.ConfigurationStaged, "configuration",
                    previousValue: null, newValue: package.Version.ToString(), cancellationToken)
                .ConfigureAwait(false);
        }

        return result;
    }

    public async Task<ConfigurationActivationResult> ActivateAsync(string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        ConfigurationActivationResult result = await _activator.ActivateStagedAsync(cancellationToken).ConfigureAwait(false);

        if (result.Succeeded)
        {
            await _auditWriter
                .RecordAsync(actor, AuditActions.ConfigurationActivated, "configuration",
                    previousValue: result.Active!.PreviousVersion?.ToString(),
                    newValue: result.Active.Version.ToString(), cancellationToken)
                .ConfigureAwait(false);
        }

        return result;
    }
}
