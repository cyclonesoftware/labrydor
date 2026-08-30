namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>How a filesystem action treats an existing destination.</summary>
public enum OverwritePolicy
{
    /// <summary>Fail the action if the destination already exists (safe default).</summary>
    Fail = 0,

    /// <summary>Leave the existing destination untouched and report success.</summary>
    Skip = 1,

    /// <summary>Replace the existing destination.</summary>
    Overwrite = 2
}

internal static class OverwritePolicyParser
{
    public static OverwritePolicy Parse(string? value)
        => value?.Trim().ToLowerInvariant() switch
        {
            "overwrite" => OverwritePolicy.Overwrite,
            "skip" => OverwritePolicy.Skip,
            _ => OverwritePolicy.Fail
        };
}
