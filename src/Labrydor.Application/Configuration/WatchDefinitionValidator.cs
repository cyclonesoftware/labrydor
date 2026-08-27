using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Default <see cref="IWatchDefinitionValidator"/> enforcing structural Watch invariants.
/// </summary>
public sealed class WatchDefinitionValidator : IWatchDefinitionValidator
{
    public ConfigurationValidationResult Validate(WatchDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        List<ConfigurationValidationError> errors = new();
        string target = definition.Id.ToString();

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchNameRequired,
                "A watch must have a name.",
                target));
        }

        if (string.IsNullOrWhiteSpace(definition.RootPath))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchRootPathRequired,
                "A watch must have a root path.",
                target));
        }

        IReadOnlyList<FilesystemEventKind> eventKinds = definition.EventKinds;
        if (eventKinds.Count == 0)
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchEventKindsRequired,
                "A watch must include at least one filesystem event kind.",
                target));
        }
        else if (eventKinds.Distinct().Count() != eventKinds.Count)
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchEventKindsDuplicated,
                "A watch must not list the same filesystem event kind more than once.",
                target));
        }

        return ConfigurationValidationResult.FromErrors(errors);
    }
}
