namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>Stable, auditable result codes returned by external process action executors.</summary>
internal static class ProcessActionResultCodes
{
    public const string Exited0 = "Exited0";
    public const string ExitCodePrefix = "ExitCode";
    public const string TimedOut = "TimedOut";
    public const string InvalidParameters = "InvalidParameters";
    public const string LaunchFailed = "LaunchFailed";
    public const string AccessDenied = "AccessDenied";
    public const string ScriptInterpolationBlocked = "ScriptInterpolationBlocked";
}
