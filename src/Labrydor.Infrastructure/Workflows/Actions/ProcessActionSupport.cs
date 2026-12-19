using System.Globalization;
using Labrydor.Application.Workflows.Actions;

namespace Labrydor.Infrastructure.Workflows.Actions;

internal static class ProcessActionSupport
{
    /// <summary>Environment variable that carries the triggering event path into script actions.</summary>
    public const string EventPathVariable = "LABRYDOR_EVENT_PATH";

    /// <summary>Environment variable that carries the previous path of a rename into script actions.</summary>
    public const string EventPreviousPathVariable = "LABRYDOR_EVENT_PREVIOUS_PATH";

    /// <summary>Environment variable that carries the watch root into script actions.</summary>
    public const string WatchRootVariable = "LABRYDOR_WATCH_ROOT";

    private static readonly IReadOnlyDictionary<string, string> NoVariables = new Dictionary<string, string>();

    private static readonly string[] ScriptTokens =
    [
        "{event.path}",
        "{event.previousPath}",
        "{watch.root}"
    ];

    public static WorkflowActionResult? BuildCommonRequest(
        WorkflowActionContext context,
        string executable,
        IReadOnlyList<string> arguments,
        out ExternalProcessLaunchRequest request,
        IReadOnlyDictionary<string, string>? scriptVariables = null,
        string? rawArguments = null)
    {
        request = new ExternalProcessLaunchRequest(
            executable,
            arguments,
            WorkingDirectory: null,
            Environment: new Dictionary<string, string>(),
            ProcessActionParameters.DefaultOutputLimitChars);

        if (string.IsNullOrWhiteSpace(executable))
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                "An executable path or name is required.");
        }

        string? workingDirectory = ProcessActionParameters.Get(context.Action, ProcessActionParameters.WorkingDirectory);
        if (workingDirectory is not null)
        {
            if (!Path.IsPathRooted(workingDirectory) || !Directory.Exists(workingDirectory))
            {
                return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                    "The optional workingDirectory parameter must be an existing absolute directory.");
            }
        }

        WorkflowActionResult? environmentError = BuildEnvironment(context, out IReadOnlyDictionary<string, string> environment);
        if (environmentError is not null)
        {
            return environmentError;
        }

        if (scriptVariables is { Count: > 0 })
        {
            // Event-derived values reach scripts only through these reserved variables; they take precedence
            // over any same-named administrator variable so a script always sees the real event value.
            Dictionary<string, string> merged = new(environment, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> variable in scriptVariables)
            {
                merged[variable.Key] = variable.Value;
            }

            environment = merged;
        }

        request = new ExternalProcessLaunchRequest(
            executable.Trim(),
            arguments,
            workingDirectory,
            environment,
            ProcessActionParameters.GetOutputLimit(context.Action),
            rawArguments);
        return null;
    }

    public static WorkflowActionResult? BuildStructuredArguments(
        WorkflowActionContext context,
        out IReadOnlyList<string> arguments)
    {
        arguments = Array.Empty<string>();
        List<(int Order, string Value)> parsed = new();

        foreach (KeyValuePair<string, string> parameter in context.Action.Parameters)
        {
            if (!parameter.Key.StartsWith(ProcessActionParameters.ArgumentPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string suffix = parameter.Key[ProcessActionParameters.ArgumentPrefix.Length..];
            if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int order) || order < 0)
            {
                return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                    $"Argument parameter '{parameter.Key}' must end with a zero-based numeric position.");
            }

            parsed.Add((order, ReplaceStructuredTokens(parameter.Value, context)));
        }

        arguments = parsed
            .OrderBy(argument => argument.Order)
            .Select(argument => argument.Value)
            .ToArray();
        return null;
    }

    public static string ReplaceStructuredTokens(string value, WorkflowActionContext context)
        => value
            .Replace("{event.path}", context.TriggerEvent.Path, StringComparison.Ordinal)
            .Replace("{event.previousPath}", context.TriggerEvent.PreviousPath ?? string.Empty, StringComparison.Ordinal)
            .Replace("{watch.root}", context.WatchRootPath, StringComparison.Ordinal);

    /// <summary>
    /// Prepares a PowerShell script. When interpolation is enabled, each path token becomes a reference to a
    /// reserved environment variable (for example <c>${env:LABRYDOR_EVENT_PATH}</c>) rather than a quoted copy
    /// of the path, so no file name can change the script's syntax. PowerShell accepts typographic quotes
    /// (U+2018..U+201B) as string delimiters, which defeats literal escaping; variable references do not parse
    /// their contents at all.
    /// </summary>
    public static WorkflowActionResult? PreparePowerShellScript(
        WorkflowActionContext context,
        string script,
        out string preparedScript,
        out IReadOnlyDictionary<string, string> scriptVariables)
    {
        preparedScript = script;
        scriptVariables = NoVariables;
        if (!ContainsScriptToken(script))
        {
            return null;
        }

        if (!ProcessActionParameters.GetBoolean(context.Action, ProcessActionParameters.AllowEventPathInterpolation))
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.ScriptInterpolationBlocked,
                "Script interpolation of event-derived paths is disabled by default. Pass the path as a structured argument, or explicitly enable interpolation.");
        }

        scriptVariables = EventVariables(context);
        preparedScript = script
            .Replace("{event.path}", "${env:" + EventPathVariable + "}", StringComparison.Ordinal)
            .Replace("{event.previousPath}", context.TriggerEvent.PreviousPath is null
                ? "$null"
                : "${env:" + EventPreviousPathVariable + "}", StringComparison.Ordinal)
            .Replace("{watch.root}", "${env:" + WatchRootVariable + "}", StringComparison.Ordinal);
        return null;
    }

    /// <summary>
    /// Prepares a shell command. When interpolation is enabled, each path token becomes a double-quoted
    /// expansion of a reserved environment variable (<c>"%LABRYDOR_EVENT_PATH%"</c> for cmd.exe,
    /// <c>"$LABRYDOR_EVENT_PATH"</c> for sh). The shell expands the value once, inside quotes, so metacharacters
    /// such as <c>&amp;</c>, <c>^</c>, <c>%</c> and <c>&gt;</c> in a file name stay literal. Windows file names cannot
    /// contain <c>"</c>, so the value cannot close the quotes. Write the token unquoted; it supplies its own quotes.
    /// </summary>
    public static WorkflowActionResult? PrepareCommandScript(
        WorkflowActionContext context,
        string script,
        out string preparedScript,
        out IReadOnlyDictionary<string, string> scriptVariables)
    {
        preparedScript = script;
        scriptVariables = NoVariables;
        if (!ContainsScriptToken(script))
        {
            return null;
        }

        if (!ProcessActionParameters.GetBoolean(context.Action, ProcessActionParameters.AllowEventPathInterpolation))
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.ScriptInterpolationBlocked,
                "Command interpolation of event-derived paths is disabled by default. Pass the path through the environment, or explicitly enable interpolation.");
        }

        scriptVariables = EventVariables(context);
        preparedScript = script
            .Replace("{event.path}", ShellVariableReference(EventPathVariable), StringComparison.Ordinal)
            .Replace("{event.previousPath}", context.TriggerEvent.PreviousPath is null
                ? "\"\""
                : ShellVariableReference(EventPreviousPathVariable), StringComparison.Ordinal)
            .Replace("{watch.root}", ShellVariableReference(WatchRootVariable), StringComparison.Ordinal);
        return null;
    }

    public static async Task<WorkflowActionResult> RunWithTimeoutAsync(
        ExternalProcessLauncher launcher,
        ExternalProcessLaunchRequest request,
        WorkflowActionContext context,
        CancellationToken cancellationToken)
    {
        ProcessSecretRedactor redactor = ProcessSecretRedactor.FromParameters(context.Action.Parameters);
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (ProcessActionParameters.GetTimeout(context.Action) is { } timeout)
        {
            timeoutCts.CancelAfter(timeout);
        }

        try
        {
            ExternalProcessLaunchResult launchResult = await launcher
                .RunAsync(request, timeoutCts.Token)
                .ConfigureAwait(false);

            return ToActionResult(launchResult, redactor);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return WorkflowActionResult.Retryable(ProcessActionResultCodes.TimedOut, "The process exceeded the configured timeout and was terminated.");
        }
        catch (ProcessLaunchException exception)
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.LaunchFailed, redactor.Redact(exception.Message));
        }
        catch (UnauthorizedAccessException exception)
        {
            return WorkflowActionResult.Retryable(ProcessActionResultCodes.AccessDenied, redactor.Redact(exception.Message));
        }
    }

    private static WorkflowActionResult? BuildEnvironment(
        WorkflowActionContext context,
        out IReadOnlyDictionary<string, string> environment)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, string> parameter in context.Action.Parameters)
        {
            if (!parameter.Key.StartsWith(ProcessActionParameters.EnvironmentPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string name = parameter.Key[ProcessActionParameters.EnvironmentPrefix.Length..];
            if (string.IsNullOrWhiteSpace(name) || name.Contains('='))
            {
                environment = values;
                return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                    $"Environment parameter '{parameter.Key}' must name one variable and must not contain '='.");
            }

            values[name] = ReplaceStructuredTokens(parameter.Value, context);
        }

        environment = values;
        return null;
    }

    private static WorkflowActionResult ToActionResult(
        ExternalProcessLaunchResult result,
        ProcessSecretRedactor redactor)
    {
        string message = FormatMessage(result, redactor);

        return result.ExitCode == 0
            ? WorkflowActionResult.Succeeded(ProcessActionResultCodes.Exited0, message)
            : WorkflowActionResult.Retryable(
                ProcessActionResultCodes.ExitCodePrefix + result.ExitCode.ToString(CultureInfo.InvariantCulture),
                message);
    }

    private static string FormatMessage(ExternalProcessLaunchResult result, ProcessSecretRedactor redactor)
    {
        string stdout = redactor.Redact(result.StandardOutput).Trim();
        string stderr = redactor.Redact(result.StandardError).Trim();
        string stdoutSuffix = result.StandardOutputTruncated ? " (truncated)" : string.Empty;
        string stderrSuffix = result.StandardErrorTruncated ? " (truncated)" : string.Empty;

        List<string> parts = [$"Exit code {result.ExitCode}."];
        if (stdout.Length > 0 || result.StandardOutputTruncated)
        {
            parts.Add($"stdout{stdoutSuffix}: {stdout}");
        }

        if (stderr.Length > 0 || result.StandardErrorTruncated)
        {
            parts.Add($"stderr{stderrSuffix}: {stderr}");
        }

        return string.Join(" ", parts);
    }

    private static bool ContainsScriptToken(string script)
        => ScriptTokens.Any(token => script.Contains(token, StringComparison.Ordinal));

    private static IReadOnlyDictionary<string, string> EventVariables(WorkflowActionContext context)
    {
        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase)
        {
            [EventPathVariable] = context.TriggerEvent.Path,
            [WatchRootVariable] = context.WatchRootPath
        };

        if (context.TriggerEvent.PreviousPath is { } previousPath)
        {
            variables[EventPreviousPathVariable] = previousPath;
        }

        return variables;
    }

    private static string ShellVariableReference(string name)
        => OperatingSystem.IsWindows()
            ? "\"%" + name + "%\""
            : "\"$" + name + "\"";
}
