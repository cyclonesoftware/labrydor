using System.Text.RegularExpressions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;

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

        ValidateFilters(definition.Filters, target, errors);

        return ConfigurationValidationResult.FromErrors(errors);
    }

    private static void ValidateFilters(
        IReadOnlyList<WatchFilter> filters,
        string target,
        List<ConfigurationValidationError> errors)
    {
        foreach (WatchFilter filter in filters)
        {
            switch (filter.Kind)
            {
                case WatchFilterKind.NameWildcard:
                case WatchFilterKind.PathWildcard:
                case WatchFilterKind.Extension:
                    RequirePattern(filter, target, errors);
                    break;

                case WatchFilterKind.Regex:
                    RequirePattern(filter, target, errors);
                    ValidateRegex(filter, target, errors);
                    break;

                case WatchFilterKind.SizeBytes:
                case WatchFilterKind.AgeSeconds:
                    if (filter.Comparison is null)
                    {
                        errors.Add(new ConfigurationValidationError(
                            ConfigurationErrorCodes.WatchFilterComparisonRequired,
                            $"A {filter.Kind} filter must specify a comparison.",
                            target));
                    }

                    if (filter.Threshold is null || filter.Threshold < 0)
                    {
                        errors.Add(new ConfigurationValidationError(
                            ConfigurationErrorCodes.WatchFilterThresholdInvalid,
                            $"A {filter.Kind} filter must specify a non-negative threshold.",
                            target));
                    }

                    break;

                case WatchFilterKind.ModifiedAfter:
                case WatchFilterKind.ModifiedBefore:
                    if (filter.TimestampUtc is null)
                    {
                        errors.Add(new ConfigurationValidationError(
                            ConfigurationErrorCodes.WatchFilterTimestampRequired,
                            $"A {filter.Kind} filter must specify a timestamp.",
                            target));
                    }

                    break;

                case WatchFilterKind.Attribute:
                    if (filter.Attribute is null or WatchFileAttributes.None)
                    {
                        errors.Add(new ConfigurationValidationError(
                            ConfigurationErrorCodes.WatchFilterAttributeRequired,
                            "An attribute filter must specify a non-empty attribute.",
                            target));
                    }

                    break;
            }
        }
    }

    private static void RequirePattern(
        WatchFilter filter,
        string target,
        List<ConfigurationValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(filter.Pattern))
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchFilterPatternRequired,
                $"A {filter.Kind} filter must specify a pattern.",
                target));
        }
    }

    private static void ValidateRegex(
        WatchFilter filter,
        string target,
        List<ConfigurationValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(filter.Pattern))
        {
            return;
        }

        try
        {
            _ = new Regex(filter.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        catch (ArgumentException exception)
        {
            errors.Add(new ConfigurationValidationError(
                ConfigurationErrorCodes.WatchFilterRegexInvalid,
                $"A regex filter has an invalid pattern: {exception.Message}",
                target));
        }
    }
}
