using Labrydor.Application.Configuration;
using Labrydor.Application.Monitoring;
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
    private readonly IWatchSessionManager? _watchSessions;
    private readonly SemaphoreSlim _applyLock = new(1, 1);

    public LocalConfigurationService(
        IEffectiveConfigurationReader configurationReader,
        IConfigurationPackageValidator packageValidator,
        IConfigurationStager stager,
        IConfigurationActivator activator,
        ILocalAuditWriter auditWriter,
        IWatchSessionManager? watchSessions = null)
    {
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _packageValidator = packageValidator ?? throw new ArgumentNullException(nameof(packageValidator));
        _stager = stager ?? throw new ArgumentNullException(nameof(stager));
        _activator = activator ?? throw new ArgumentNullException(nameof(activator));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
        _watchSessions = watchSessions;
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

            if (_watchSessions is not null)
            {
                await _watchSessions.ApplyActiveConfigurationAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return result;
    }

    public async Task<ConfigurationApplyResult> ApplyChangesAsync(
        ConfigurationPackage package,
        ConfigurationVersion? expectedActiveVersion,
        string actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        await _applyLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EffectiveConfiguration current = await GetEffectiveAsync(cancellationToken).ConfigureAwait(false);
            if (current.Version != expectedActiveVersion)
            {
                return ConfigurationApplyResult.Conflict(current.Version);
            }

            ConfigurationValidationResult validation = Validate(package);
            if (!validation.IsValid)
            {
                return ConfigurationApplyResult.ValidationFailed(validation);
            }

            ConfigurationStagingResult staged = await StageAsync(package, actor, cancellationToken).ConfigureAwait(false);
            if (!staged.Succeeded)
            {
                return ConfigurationApplyResult.ValidationFailed(staged.Validation);
            }

            ConfigurationActivationResult activated = await ActivateAsync(actor, cancellationToken).ConfigureAwait(false);
            return activated.Succeeded
                ? ConfigurationApplyResult.Success(activated.Active!.Version)
                : ConfigurationApplyResult.ActivationFailed(activated.FailureReason ?? "Configuration activation failed.");
        }
        finally
        {
            _applyLock.Release();
        }
    }
}
