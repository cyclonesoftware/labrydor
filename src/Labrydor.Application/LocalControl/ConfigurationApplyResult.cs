using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;

namespace Labrydor.Application.LocalControl;

public sealed record ConfigurationApplyResult(
    bool Succeeded,
    ConfigurationVersion? ActiveVersion,
    string? FailureReason,
    ConfigurationValidationResult Validation)
{
    public static ConfigurationApplyResult Success(ConfigurationVersion version)
        => new(true, version, null, ConfigurationValidationResult.Success);

    public static ConfigurationApplyResult ValidationFailed(ConfigurationValidationResult validation)
        => new(false, null, "The configuration has validation errors.", validation);

    public static ConfigurationApplyResult Conflict(ConfigurationVersion? activeVersion)
        => new(false, activeVersion, "The active configuration changed. Reload before applying changes.", ConfigurationValidationResult.Success);

    public static ConfigurationApplyResult ActivationFailed(string reason)
        => new(false, null, reason, ConfigurationValidationResult.Success);
}
