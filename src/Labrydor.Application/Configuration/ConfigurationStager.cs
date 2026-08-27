using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IConfigurationStager"/> combining package validation with authority policy.
/// </summary>
public sealed class ConfigurationStager : IConfigurationStager
{
    private readonly IConfigurationPackageValidator _packageValidator;
    private readonly IManagementAuthorityProvider _authorityProvider;
    private readonly IConfigurationSource _source;
    private readonly IClock _clock;

    public ConfigurationStager(
        IConfigurationPackageValidator packageValidator,
        IManagementAuthorityProvider authorityProvider,
        IConfigurationSource source,
        IClock clock)
    {
        _packageValidator = packageValidator ?? throw new ArgumentNullException(nameof(packageValidator));
        _authorityProvider = authorityProvider ?? throw new ArgumentNullException(nameof(authorityProvider));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<ConfigurationStagingResult> StageAsync(
        ConfigurationPackage package,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);

        List<ConfigurationValidationError> errors = new(_packageValidator.Validate(package).Errors);
        errors.AddRange(FindAuthorityViolations(package));

        if (errors.Count > 0)
        {
            return ConfigurationStagingResult.Failure(ConfigurationValidationResult.FromErrors(errors));
        }

        StagedConfiguration staged = new(package, _clock.UtcNow);
        await _source.SaveStagedConfigurationAsync(staged, cancellationToken).ConfigureAwait(false);
        return ConfigurationStagingResult.Success(staged);
    }

    private IEnumerable<ConfigurationValidationError> FindAuthorityViolations(ConfigurationPackage package)
    {
        foreach (WatchDefinition watch in package.Watches)
        {
            if (!_authorityProvider.CanStageLocally(watch.Ownership))
            {
                yield return AuthorityViolation(watch.Ownership, watch.Id.ToString());
            }
        }

        foreach (WorkflowDefinition workflow in package.Workflows)
        {
            if (!_authorityProvider.CanStageLocally(workflow.Ownership))
            {
                yield return AuthorityViolation(workflow.Ownership, workflow.Id.ToString());
            }
        }
    }

    private ConfigurationValidationError AuthorityViolation(ConfigurationObjectOwnership ownership, string target)
        => new(
            ConfigurationErrorCodes.StagingNotPermittedByAuthority,
            $"Management authority {_authorityProvider.Authority} does not permit locally staging a {ownership} object.",
            target);
}
