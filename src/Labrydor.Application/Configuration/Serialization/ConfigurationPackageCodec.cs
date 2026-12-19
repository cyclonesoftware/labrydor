using System.Text.Json;
using System.Text.Json.Serialization;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Configuration.Serialization;

/// <summary>
/// Converts <see cref="ConfigurationPackage"/> to and from the shared Local API / persistence document.
/// JSON is camelCase with string enums so stored bytes match the HTTP contract.
/// </summary>
public static class ConfigurationPackageCodec
{
    public const int CurrentFormatVersion = 1;

    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public static string Serialize(ConfigurationPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        PersistedConfigurationDocument document = new(CurrentFormatVersion, ToDocument(package));
        return JsonSerializer.Serialize(document, JsonOptions);
    }

    public static ConfigurationPackage Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("Configuration package JSON must not be blank.");
        }

        PersistedConfigurationDocument document = JsonSerializer.Deserialize<PersistedConfigurationDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("Configuration package JSON is empty.");

        if (document.FormatVersion != CurrentFormatVersion)
        {
            throw new InvalidOperationException(
                $"Unsupported configuration package format version {document.FormatVersion}; supported version is {CurrentFormatVersion}.");
        }

        if (document.Package is null)
        {
            throw new InvalidOperationException("Configuration package JSON is missing the package document.");
        }

        return ToPackage(document.Package);
    }

    public static ConfigurationPackageDocument ToDocument(ConfigurationPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        return new ConfigurationPackageDocument(
            (int)package.Version.Value,
            package.Watches.Select(ToWatch).ToArray(),
            package.Workflows.Select(ToWorkflow).ToArray());
    }

    public static ConfigurationPackage ToPackage(ConfigurationPackageDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        WatchDefinition[] watches = (document.Watches ?? Array.Empty<WatchDocument>())
            .Select(ToWatch)
            .ToArray();
        WorkflowDefinition[] workflows = (document.Workflows ?? Array.Empty<WorkflowDocument>())
            .Select(ToWorkflow)
            .ToArray();

        return new ConfigurationPackage(new ConfigurationVersion(document.Version), watches, workflows);
    }

    private static WatchDocument ToWatch(WatchDefinition watch)
        => new(
            watch.Id.Value,
            watch.Name,
            watch.RootPath,
            watch.MonitoringMode.ToString(),
            watch.EventKinds.Select(kind => kind.ToString()).ToArray(),
            watch.WorkflowId?.Value,
            watch.Filters.Select(ToFilter).ToArray(),
            watch.Ownership.ToString());

    private static WatchDefinition ToWatch(WatchDocument document)
        => new(
            new WatchId(document.Id ?? Guid.NewGuid()),
            document.Name,
            document.RootPath,
            ParseRequired<WatchMonitoringMode>(document.MonitoringMode, nameof(document.MonitoringMode)),
            (document.EventKinds ?? Array.Empty<string>())
                .Select(kind => ParseRequired<FilesystemEventKind>(kind, "eventKinds"))
                .ToArray(),
            document.WorkflowId is { } workflowId ? new WorkflowId(workflowId) : null,
            ParseOwnership(document.Ownership),
            (document.Filters ?? Array.Empty<FilterDocument>()).Select(ToFilter).ToArray());

    private static FilterDocument ToFilter(WatchFilter filter)
        => new(
            filter.Effect.ToString(),
            filter.Kind.ToString(),
            filter.Pattern,
            filter.Comparison?.ToString(),
            filter.Threshold,
            filter.TimestampUtc,
            filter.Attribute?.ToString());

    private static WatchFilter ToFilter(FilterDocument document)
        => new(
            ParseRequired<WatchFilterEffect>(document.Effect, nameof(document.Effect)),
            ParseRequired<WatchFilterKind>(document.Kind, nameof(document.Kind)),
            document.Pattern,
            document.Comparison is null ? null : ParseRequired<WatchFilterComparison>(document.Comparison, nameof(document.Comparison)),
            document.Threshold,
            document.TimestampUtc,
            document.Attribute is null ? null : ParseRequired<WatchFileAttributes>(document.Attribute, nameof(document.Attribute)));

    private static WorkflowDocument ToWorkflow(WorkflowDefinition workflow)
        => new(
            workflow.Id.Value,
            workflow.Name,
            workflow.Actions.Select(ToAction).ToArray(),
            workflow.Ownership.ToString());

    private static WorkflowDefinition ToWorkflow(WorkflowDocument document)
        => new(
            new WorkflowId(document.Id ?? Guid.NewGuid()),
            document.Name,
            (document.Actions ?? Array.Empty<ActionDocument>()).Select(ToAction).ToArray(),
            ParseOwnership(document.Ownership));

    private static ActionDocument ToAction(WorkflowActionDefinition action)
        => new(
            action.Id.Value,
            action.Order,
            action.Name,
            action.Kind.ToString(),
            action.Parameters.Count == 0 ? null : new Dictionary<string, string>(action.Parameters, StringComparer.Ordinal));

    private static WorkflowActionDefinition ToAction(ActionDocument document)
        => new(
            new WorkflowActionId(document.Id ?? Guid.NewGuid()),
            document.Order,
            document.Name,
            ParseRequired<WorkflowActionKind>(document.Kind, nameof(document.Kind)),
            document.Parameters);

    private static ConfigurationObjectOwnership ParseOwnership(string? ownership)
        => string.IsNullOrWhiteSpace(ownership)
            ? ConfigurationObjectOwnership.LocalOwned
            : ParseRequired<ConfigurationObjectOwnership>(ownership, "ownership");

    private static TEnum ParseRequired<TEnum>(string? value, string name)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value) || !Enum.TryParse(value, ignoreCase: true, out TEnum parsed))
        {
            throw new FormatException($"'{name}' value '{value}' is not a valid {typeof(TEnum).Name}.");
        }

        return parsed;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        JsonSerializerOptions options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
