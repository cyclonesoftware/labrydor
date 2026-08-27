using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Validates a single <see cref="WatchDefinition"/> in isolation.
/// </summary>
/// <remarks>
/// This contract is shared by the Local Controller today and, in the future, by an Enterprise
/// Controller. It validates one Watch definition without regard to other objects in a package;
/// cross-object concerns are handled by <see cref="IConfigurationPackageValidator"/>.
/// </remarks>
public interface IWatchDefinitionValidator
{
    ConfigurationValidationResult Validate(WatchDefinition definition);
}
