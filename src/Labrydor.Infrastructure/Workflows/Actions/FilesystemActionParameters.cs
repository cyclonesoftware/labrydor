using Labrydor.Domain.Configuration;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Parameter keys and helpers shared by the filesystem action executors. Values come from the neutral
/// string map on <see cref="WorkflowActionDefinition"/>.
/// </summary>
public static class FilesystemActionParameters
{
    public const string Source = "source";
    public const string DestinationDirectory = "destinationDirectory";
    public const string DestinationFileName = "destinationFileName";
    public const string NewName = "newName";
    public const string Path = "path";
    public const string SourceDirectory = "sourceDirectory";
    public const string ArchiveName = "archiveName";
    public const string Overwrite = "overwrite";

    public static string? Get(WorkflowActionDefinition action, string key)
        => action.Parameters.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    public static OverwritePolicy OverwritePolicy(WorkflowActionDefinition action)
        => OverwritePolicyParser.Parse(Get(action, Overwrite));
}
