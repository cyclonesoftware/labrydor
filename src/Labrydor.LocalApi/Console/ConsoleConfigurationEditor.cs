using System.Globalization;
using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.LocalApi.Console;

public static class ConsoleConfigurationEditor
{
    public static ConfigurationPackage CreatePackage(
        EffectiveConfiguration current,
        IReadOnlyList<WatchDefinition> watches,
        IReadOnlyList<WorkflowDefinition> workflows)
    {
        long nextVersion = (current.Version?.Value ?? 0) + 1;
        return new ConfigurationPackage(new ConfigurationVersion(nextVersion), watches, workflows);
    }

    public static string RenderFilters(IReadOnlyList<WatchFilter> filters)
        => string.Join(
            Environment.NewLine,
            filters.Select(filter => string.Join(
                "|",
                filter.Effect,
                filter.Kind,
                filter.Pattern,
                filter.Comparison,
                filter.Threshold?.ToString(CultureInfo.InvariantCulture),
                filter.TimestampUtc?.ToString("O", CultureInfo.InvariantCulture),
                filter.Attribute)));

    public static IReadOnlyList<WatchFilter> ParseFilters(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<WatchFilter>();
        }

        List<WatchFilter> filters = new();
        foreach (string rawLine in text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = rawLine.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
            {
                throw new FormatException("Each filter must start with effect and kind.");
            }

            WatchFilterEffect effect = ParseEnum<WatchFilterEffect>(parts[0], "filter effect");
            WatchFilterKind kind = ParseEnum<WatchFilterKind>(parts[1], "filter kind");
            string? pattern = Read(parts, 2);
            WatchFilterComparison? comparison = Read(parts, 3) is { } comparisonText
                ? ParseEnum<WatchFilterComparison>(comparisonText, "filter comparison")
                : null;
            long? threshold = Read(parts, 4) is { } thresholdText
                ? long.Parse(thresholdText, NumberStyles.Integer, CultureInfo.InvariantCulture)
                : null;
            DateTimeOffset? timestamp = Read(parts, 5) is { } timestampText
                ? DateTimeOffset.Parse(timestampText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
                : null;
            WatchFileAttributes? attribute = Read(parts, 6) is { } attributeText
                ? ParseEnum<WatchFileAttributes>(attributeText, "filter attribute")
                : null;

            filters.Add(new WatchFilter(effect, kind, pattern, comparison, threshold, timestamp, attribute));
        }

        return filters;
    }

    public static string RenderParameters(IReadOnlyDictionary<string, string> parameters)
        => string.Join(Environment.NewLine, parameters.Select(pair => $"{pair.Key}={pair.Value}"));

    public static string RenderActions(IReadOnlyList<WorkflowActionDefinition> actions)
        => string.Join(
            Environment.NewLine,
            actions.OrderBy(action => action.Order).Select(action =>
            {
                string parameters = string.Join(";", action.Parameters.Select(pair => $"{pair.Key}={pair.Value}"));
                return string.Join("|", action.Order.ToString(CultureInfo.InvariantCulture), action.Name, action.Kind, "false", parameters);
            }));

    public static IReadOnlyList<WorkflowActionDefinition> ParseActions(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<WorkflowActionDefinition>();
        }

        List<WorkflowActionDefinition> actions = new();
        foreach (string rawLine in text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = rawLine.Split('|', 5, StringSplitOptions.TrimEntries);
            if (parts.Length < 3)
            {
                throw new FormatException("Each action line must include order, name, and kind.");
            }

            int order = int.Parse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture);
            string name = parts[1];
            WorkflowActionKind kind = ParseEnum<WorkflowActionKind>(parts[2], "action kind");
            bool confirmed = parts.Length > 3 && bool.TryParse(parts[3], out bool parsedConfirmed) && parsedConfirmed;
            Dictionary<string, string> parameters = ParseInlineParameters(parts.Length > 4 ? parts[4] : null);

            ActionKindSchema schema = ActionParameterSchema.For(kind);
            foreach (ActionParameterField field in schema.Parameters)
            {
                if (!parameters.ContainsKey(field.Name) && field.DefaultValue is not null)
                {
                    parameters[field.Name] = field.DefaultValue;
                }
            }

            if (schema.RequiresDestructiveConfirmation && !confirmed)
            {
                throw new FormatException($"Action '{name}' is destructive. Set the confirm column to true before applying.");
            }

            if (parameters.TryGetValue("overwrite", out string? overwrite)
                && !string.Equals(overwrite, "Fail", StringComparison.OrdinalIgnoreCase)
                && !confirmed)
            {
                throw new FormatException($"Action '{name}' changes overwrite behavior. Set the confirm column to true before applying.");
            }

            actions.Add(new WorkflowActionDefinition(WorkflowActionId.New(), order, name, kind, parameters));
        }

        return actions;
    }

    public static IReadOnlyDictionary<string, string> ParseParameters(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        Dictionary<string, string> parameters = new(StringComparer.Ordinal);
        foreach (string rawLine in text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int equals = rawLine.IndexOf('=');
            if (equals <= 0)
            {
                throw new FormatException("Action parameters must use key=value lines.");
            }

            string key = rawLine[..equals].Trim();
            string value = rawLine[(equals + 1)..].Trim();
            if (key.Length == 0)
            {
                throw new FormatException("Action parameter names must not be blank.");
            }

            parameters[key] = value;
        }

        return parameters;
    }

    private static Dictionary<string, string> ParseInlineParameters(string? text)
    {
        Dictionary<string, string> parameters = new(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text))
        {
            return parameters;
        }

        foreach (string entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int equals = entry.IndexOf('=');
            if (equals <= 0)
            {
                throw new FormatException("Inline action parameters must use key=value entries separated by semicolons.");
            }

            parameters[entry[..equals].Trim()] = entry[(equals + 1)..].Trim();
        }

        return parameters;
    }

    public static string DescribeValidation(ConfigurationValidationResult validation)
        => validation.IsValid
            ? "Configuration is valid."
            : string.Join(" ", validation.Errors.Select(error => $"{HumanizeCode(error.Code)}: {error.Message}"));

    public static string HumanizeCode(string code)
        => string.Concat(code.Select((ch, index) => index > 0 && char.IsUpper(ch) ? " " + ch : ch.ToString()));

    private static string? Read(string[] parts, int index)
        => parts.Length > index && !string.IsNullOrWhiteSpace(parts[index]) ? parts[index] : null;

    private static TEnum ParseEnum<TEnum>(string value, string label)
        where TEnum : struct, Enum
        => Enum.TryParse(value, ignoreCase: true, out TEnum parsed)
            ? parsed
            : throw new FormatException($"'{value}' is not a valid {label}.");
}
