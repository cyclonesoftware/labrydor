namespace Labrydor.Application.Configuration;

/// <summary>
/// Stable validation error codes shared across the configuration validators.
/// </summary>
/// <remarks>
/// Codes are stable identifiers so local administration surfaces and tests can reason about specific
/// problems without matching on human-readable messages.
/// </remarks>
public static class ConfigurationErrorCodes
{
    public const string WatchNameRequired = "watch.name.required";
    public const string WatchRootPathRequired = "watch.rootPath.required";
    public const string WatchEventKindsRequired = "watch.eventKinds.required";
    public const string WatchEventKindsDuplicated = "watch.eventKinds.duplicated";
    public const string WatchFilterPatternRequired = "watch.filter.pattern.required";
    public const string WatchFilterRegexInvalid = "watch.filter.regex.invalid";
    public const string WatchFilterComparisonRequired = "watch.filter.comparison.required";
    public const string WatchFilterThresholdInvalid = "watch.filter.threshold.invalid";
    public const string WatchFilterTimestampRequired = "watch.filter.timestamp.required";
    public const string WatchFilterAttributeRequired = "watch.filter.attribute.required";

    public const string WorkflowNameRequired = "workflow.name.required";
    public const string WorkflowActionsRequired = "workflow.actions.required";
    public const string WorkflowActionOrderNotUnique = "workflow.action.order.notUnique";

    public const string ActionNameRequired = "action.name.required";
    public const string ActionOrderInvalid = "action.order.invalid";

    public const string PackageWatchIdDuplicated = "package.watch.id.duplicated";
    public const string PackageWorkflowIdDuplicated = "package.workflow.id.duplicated";
    public const string PackageWorkflowActionIdDuplicated = "package.workflow.action.id.duplicated";
    public const string PackageWatchWorkflowReferenceMissing = "package.watch.workflowReference.missing";

    public const string StagingNotPermittedByAuthority = "staging.authority.notPermitted";
}
