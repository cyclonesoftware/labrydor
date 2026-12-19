using System.Globalization;
using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.LocalApi.Console;

public sealed class WorkflowEditorDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long? ExpectedVersion { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TriggerMode { get; set; } = "new";
    public Guid? WatchId { get; set; }
    public Guid NewWatchId { get; set; } = Guid.NewGuid();
    public string WatchName { get; set; } = string.Empty;
    public string RootPath { get; set; } = string.Empty;
    public string MonitoringMode { get; set; } = "Automatic";
    public List<string> EventKinds { get; set; } = ["FileCreated"];
    public string IncludePatterns { get; set; } = string.Empty;
    public string ExcludePatterns { get; set; } = string.Empty;
    public List<WorkflowEditorStep> Steps { get; set; } = [];
}

public sealed class WorkflowEditorStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "CopyFile";
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.Ordinal);
    public bool RiskConfirmed { get; set; }
}

public sealed record WorkflowEditorBuild(
    ConfigurationPackage? Package, WorkflowDefinition? Workflow, WatchDefinition? TestWatch,
    IReadOnlyDictionary<string, string> Errors, IReadOnlyList<string> Impact);

public static class WorkflowEditorBuilder
{
    public static WorkflowEditorDocument FromWorkflow(WorkflowDefinition workflow, long? version)
        => new()
        {
            Id = workflow.Id.Value, Name = workflow.Name, ExpectedVersion = version, TriggerMode = "keep",
            Steps = workflow.Actions.OrderBy(action => action.Order).Select(action => new WorkflowEditorStep
            {
                Id = action.Id.Value, Name = action.Name, Kind = action.Kind.ToString(),
                Parameters = new Dictionary<string, string>(action.Parameters, StringComparer.Ordinal)
            }).ToList()
        };

    public static WorkflowEditorBuild Build(WorkflowEditorDocument document, EffectiveConfiguration current)
    {
        Dictionary<string, string> errors = new(StringComparer.Ordinal);
        List<string> impact = [];
        if (document.Id == Guid.Empty) { errors["name"] = "Reload the editor to create a workflow identifier."; }
        if (string.IsNullOrWhiteSpace(document.Name)) { errors["name"] = "Give this workflow a name."; }
        if (current.Version?.Value != document.ExpectedVersion)
        {
            errors["configuration"] = "Configuration changed since you opened this draft. Save the draft, reload, and review it against the latest configuration.";
        }

        WorkflowDefinition? original = current.Workflows.FirstOrDefault(workflow => workflow.Id.Value == document.Id);
        if (original is { Ownership: not ConfigurationObjectOwnership.LocalOwned })
        {
            errors["name"] = "This workflow is managed outside the local console.";
        }

        List<WorkflowActionDefinition> actions = [];
        if (document.Steps is null || document.Steps.Count is < 1 or > 100)
        {
            errors["steps"] = "Add between 1 and 100 actions.";
        }
        else
        {
            HashSet<Guid> ids = [];
            for (int i = 0; i < document.Steps.Count; i++)
            {
                WorkflowEditorStep step = document.Steps[i];
                string key = $"steps.{i}";
                if (step is null) { errors[key] = "Choose an action."; continue; }
                if (step.Id == Guid.Empty || !ids.Add(step.Id)) { errors[key] = "Each action needs its own identifier. Remove and add this action again."; continue; }
                if (string.IsNullOrWhiteSpace(step.Name)) { errors[$"{key}.name"] = "Name this action."; }
                ActionKindSchema? schema = ActionParameterSchema.All.FirstOrDefault(item => item.Kind.ToString() == step.Kind);
                if (schema is null) { errors[key] = "Choose a supported action type."; continue; }
                if (step.Parameters is null || step.Parameters.Count > 128)
                {
                    errors[key] = "This action has too many or invalid options.";
                    continue;
                }

                Dictionary<string, string> parameters = new(step.Parameters, StringComparer.Ordinal);
                bool risky = schema.RequiresDestructiveConfirmation;
                foreach (ActionParameterField field in schema.Parameters)
                {
                    parameters.TryGetValue(field.Name, out string? value);
                    // Defaults apply only to absent fields; never replace an explicitly selected value.
                    if (value is null && field.DefaultValue is not null) { value = parameters[field.Name] = field.DefaultValue; }
                    string fieldKey = $"{key}.parameters.{field.Name}";
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        if (field.IsRequired) { errors[fieldKey] = $"{field.Label} is required."; }
                        continue;
                    }
                    if (field.InputKind == ActionParameterInputKind.Number
                        && (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                            || number < (field.Name == "outputLimitChars" ? 0 : 1)
                            || (field.Name.Contains("port", StringComparison.OrdinalIgnoreCase) && number > 65535)))
                    {
                        errors[fieldKey] = $"Enter a valid number for {field.Label.ToLowerInvariant()}.";
                    }
                    if (field.InputKind == ActionParameterInputKind.Boolean && !bool.TryParse(value, out _))
                    {
                        errors[fieldKey] = "Choose on or off.";
                    }
                    if (field.InputKind == ActionParameterInputKind.SecretReference && (!value.StartsWith("secret://", StringComparison.Ordinal) || value.Length <= 9))
                    {
                        errors[fieldKey] = "Choose a saved secret reference, such as secret://mail-password.";
                    }
                    if (field.Choices is not null && !field.Choices.Contains(value, StringComparer.OrdinalIgnoreCase))
                    {
                        errors[fieldKey] = $"Choose a listed {field.Label.ToLowerInvariant()}.";
                    }
                    if (field.IsRisky && ((bool.TryParse(value, out bool enabled) && enabled)
                        || (field.Name == "overwrite" && !value.Equals("Fail", StringComparison.OrdinalIgnoreCase)))) { risky = true; }
                }
                if (schema.Kind == WorkflowActionKind.HttpRequest && parameters.TryGetValue("url", out string? url)
                    && (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("https" or "http")))
                {
                    errors[$"{key}.parameters.url"] = "Enter a full HTTP or HTTPS URL.";
                }
                if (risky && !step.RiskConfirmed) { errors[$"{key}.riskConfirmed"] = "Confirm the effects of this action before continuing."; }
                actions.Add(new WorkflowActionDefinition(new WorkflowActionId(step.Id), i + 1, step.Name, schema.Kind, parameters));
            }
        }

        if (document.Id == Guid.Empty) { return new(null, null, null, errors, impact); }
        WorkflowDefinition workflow = new(new WorkflowId(document.Id), document.Name, actions, original?.Ownership ?? ConfigurationObjectOwnership.LocalOwned);
        List<WatchDefinition> watches = current.Watches.ToList();
        WatchDefinition? testWatch = null;
        switch (document.TriggerMode)
        {
            case "keep":
                testWatch = watches.FirstOrDefault(watch => watch.WorkflowId == workflow.Id);
                break;
            case "existing":
                WatchDefinition? selected = watches.FirstOrDefault(watch => watch.Id.Value == document.WatchId);
                if (selected is null) { errors["watchId"] = "Choose an existing watch."; }
                else if (selected.Ownership != ConfigurationObjectOwnership.LocalOwned) { errors["watchId"] = "This watch is managed outside the local console."; }
                else
                {
                    testWatch = new WatchDefinition(selected.Id, selected.Name, selected.RootPath, selected.MonitoringMode,
                        selected.EventKinds, workflow.Id, selected.Ownership, selected.Filters);
                    watches[watches.IndexOf(selected)] = testWatch;
                    if (selected.WorkflowId is { } previous && previous != workflow.Id)
                    {
                        string previousName = current.Workflows.FirstOrDefault(item => item.Id == previous)?.Name ?? "another workflow";
                        impact.Add($"{selected.Name} will switch from {previousName} to {document.Name}.");
                    }
                }
                break;
            case "new":
                if (document.NewWatchId == Guid.Empty || watches.Any(watch => watch.Id.Value == document.NewWatchId)) { errors["rootPath"] = "Reload the editor to create a new watch identifier."; }
                if (string.IsNullOrWhiteSpace(document.RootPath) || !Path.IsPathFullyQualified(document.RootPath)) { errors["rootPath"] = "Enter a full folder path on this Agent, such as C:\\Incoming or a UNC share."; }
                if (string.IsNullOrWhiteSpace(document.WatchName)) { errors["watchName"] = "Give the folder watch a name."; }
                if (!Enum.TryParse(document.MonitoringMode, out WatchMonitoringMode mode) || !Enum.IsDefined(mode)) { errors["monitoringMode"] = "Choose a monitoring mode."; }
                List<FilesystemEventKind> events = [];
                foreach (string kind in document.EventKinds ?? [])
                {
                    if (Enum.TryParse(kind, out FilesystemEventKind parsed) && Enum.IsDefined(parsed)) { events.Add(parsed); }
                    else { errors["eventKinds"] = "Choose valid file events."; }
                }
                if (events.Count == 0) { errors["eventKinds"] = "Choose at least one file event."; }
                List<WatchFilter> filters = [];
                AddPatterns(filters, document.IncludePatterns, WatchFilterEffect.Include);
                AddPatterns(filters, document.ExcludePatterns, WatchFilterEffect.Exclude);
                if (document.NewWatchId == Guid.Empty) { break; }
                testWatch = new WatchDefinition(new WatchId(document.NewWatchId), document.WatchName, document.RootPath,
                    mode, events.Distinct().ToList(), workflow.Id, ConfigurationObjectOwnership.LocalOwned, filters);
                watches.Add(testWatch);
                impact.Add($"Create and start the watch {document.WatchName} at {document.RootPath}.");
                break;
            default:
                errors["triggerMode"] = "Choose how this workflow will be triggered.";
                break;
        }
        foreach (WatchDefinition watch in watches.Where(watch => watch.WorkflowId == workflow.Id))
        {
            impact.Add($"{watch.Name} ({watch.RootPath}) will run this sequence for {string.Join(", ", watch.EventKinds)}.");
        }
        if (!watches.Any(watch => watch.WorkflowId == workflow.Id)) { impact.Add("No watch is attached. This workflow will not run automatically until you attach one."); }
        if (errors.Count > 0) { return new(null, null, testWatch, errors, impact); }
        ConfigurationPackage package = ConsoleConfigurationEditor.CreatePackage(current, watches,
            current.Workflows.Where(item => item.Id != workflow.Id).Append(workflow).ToList());
        return new(package, workflow, testWatch, errors, impact);
    }

    private static void AddPatterns(List<WatchFilter> filters, string? text, WatchFilterEffect effect)
    {
        foreach (string pattern in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            filters.Add(new WatchFilter(effect, WatchFilterKind.NameWildcard, pattern));
        }
    }
}
