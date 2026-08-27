namespace Labrydor.Application.Configuration;

/// <summary>
/// The outcome of validating a configuration definition or package.
/// </summary>
/// <remarks>
/// Validation collects every problem rather than failing on the first one, so a local administrator
/// can correct a configuration in a single pass. A result is valid only when it contains no errors.
/// </remarks>
public sealed class ConfigurationValidationResult
{
    public static ConfigurationValidationResult Success { get; } =
        new(Array.Empty<ConfigurationValidationError>());

    public ConfigurationValidationResult(IReadOnlyList<ConfigurationValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = errors;
    }

    public IReadOnlyList<ConfigurationValidationError> Errors { get; }

    public bool IsValid => Errors.Count == 0;

    public static ConfigurationValidationResult FromErrors(IEnumerable<ConfigurationValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        IReadOnlyList<ConfigurationValidationError> materialized = errors.ToList();
        return materialized.Count == 0 ? Success : new ConfigurationValidationResult(materialized);
    }
}
