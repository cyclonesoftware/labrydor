namespace Labrydor.Application.Configuration;

/// <summary>
/// The outcome of attempting to stage a configuration package.
/// </summary>
/// <remarks>
/// When staging fails, no staged configuration is written and the currently active configuration is
/// untouched. The <see cref="Validation"/> result describes every reason staging was rejected.
/// </remarks>
public sealed record ConfigurationStagingResult(
    bool Succeeded,
    ConfigurationValidationResult Validation,
    StagedConfiguration? Staged)
{
    public static ConfigurationStagingResult Failure(ConfigurationValidationResult validation)
        => new(false, validation, null);

    public static ConfigurationStagingResult Success(StagedConfiguration staged)
        => new(true, ConfigurationValidationResult.Success, staged);
}
