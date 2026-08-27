using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Validates a complete <see cref="ConfigurationPackage"/>, including cross-object integrity.
/// </summary>
/// <remarks>
/// Package validation composes the per-definition validators and adds package-level rules such as
/// unique identifiers and resolvable Watch-to-Workflow references. It does not enforce management
/// authority; that is applied during staging where the current authority is known.
/// </remarks>
public interface IConfigurationPackageValidator
{
    ConfigurationValidationResult Validate(ConfigurationPackage package);
}
