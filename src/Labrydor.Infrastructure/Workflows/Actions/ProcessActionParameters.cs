using System.Globalization;
using Labrydor.Domain.Configuration;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Parameter keys and helpers shared by external process action executors.
/// </summary>
public static class ProcessActionParameters
{
    public const string Executable = "executable";
    public const string PowerShellExecutable = "powerShellExecutable";
    public const string ShellExecutable = "shellExecutable";
    public const string Script = "script";
    public const string Command = "command";
    public const string WorkingDirectory = "workingDirectory";
    public const string TimeoutSeconds = "timeoutSeconds";
    public const string TimeoutMilliseconds = "timeoutMilliseconds";
    public const string OutputLimitChars = "outputLimitChars";
    public const string AllowEventPathInterpolation = "allowEventPathInterpolation";

    public const string ArgumentPrefix = "argument.";
    public const string EnvironmentPrefix = "environment.";
    public const string RedactPrefix = "redact.";

    public const int DefaultOutputLimitChars = 8192;
    public const int MaxOutputLimitChars = 65536;

    public static string? Get(WorkflowActionDefinition action, string key)
        => action.Parameters.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    public static bool GetBoolean(WorkflowActionDefinition action, string key)
        => Get(action, key) is { } value
            && bool.TryParse(value, out bool parsed)
            && parsed;

    public static int GetOutputLimit(WorkflowActionDefinition action)
    {
        string? configured = Get(action, OutputLimitChars);
        if (configured is null
            || !int.TryParse(configured, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit))
        {
            return DefaultOutputLimitChars;
        }

        return Math.Clamp(limit, 0, MaxOutputLimitChars);
    }

    public static TimeSpan? GetTimeout(WorkflowActionDefinition action)
    {
        if (Get(action, TimeoutMilliseconds) is { } milliseconds
            && int.TryParse(milliseconds, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedMilliseconds)
            && parsedMilliseconds > 0)
        {
            return TimeSpan.FromMilliseconds(parsedMilliseconds);
        }

        if (Get(action, TimeoutSeconds) is { } seconds
            && int.TryParse(seconds, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSeconds)
            && parsedSeconds > 0)
        {
            return TimeSpan.FromSeconds(parsedSeconds);
        }

        return null;
    }
}
