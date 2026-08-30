using System.Globalization;
using Labrydor.Application.Workflows.Actions;

namespace Labrydor.Infrastructure.Workflows.Actions;

internal static class ProcessActionSupport
{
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
        out ExternalProcessLaunchRequest request)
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

        request = new ExternalProcessLaunchRequest(
            executable.Trim(),
            arguments,
            workingDirectory,
            environment,
            ProcessActionParameters.GetOutputLimit(context.Action));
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

    public static WorkflowActionResult? PreparePowerShellScript(
        WorkflowActionContext context,
        string script,
        out string preparedScript)
    {
        preparedScript = script;
        if (!ContainsScriptToken(script))
        {
            return null;
        }

        if (!ProcessActionParameters.GetBoolean(context.Action, ProcessActionParameters.AllowEventPathInterpolation))
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.ScriptInterpolationBlocked,
                "Script interpolation of event-derived paths is disabled by default. Pass the path as a structured argument, or explicitly enable interpolation.");
        }

        preparedScript = script
            .Replace("{event.path}", PowerShellSingleQuotedLiteral(context.TriggerEvent.Path), StringComparison.Ordinal)
            .Replace("{event.previousPath}", context.TriggerEvent.PreviousPath is null
                ? "$null"
                : PowerShellSingleQuotedLiteral(context.TriggerEvent.PreviousPath), StringComparison.Ordinal)
            .Replace("{watch.root}", PowerShellSingleQuotedLiteral(context.WatchRootPath), StringComparison.Ordinal);
        return null;
    }

    public static WorkflowActionResult? PrepareCommandScript(
        WorkflowActionContext context,
        string script,
        out string preparedScript)
    {
        preparedScript = script;
        if (!ContainsScriptToken(script))
        {
            return null;
        }

        if (!ProcessActionParameters.GetBoolean(context.Action, ProcessActionParameters.AllowEventPathInterpolation))
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.ScriptInterpolationBlocked,
                "Command interpolation of event-derived paths is disabled by default. Pass the path through the environment, or explicitly enable interpolation.");
        }

        preparedScript = script
            .Replace("{event.path}", CommandQuotedLiteral(context.TriggerEvent.Path), StringComparison.Ordinal)
            .Replace("{event.previousPath}", CommandQuotedLiteral(context.TriggerEvent.PreviousPath ?? string.Empty), StringComparison.Ordinal)
            .Replace("{watch.root}", CommandQuotedLiteral(context.WatchRootPath), StringComparison.Ordinal);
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

    private static string PowerShellSingleQuotedLiteral(string value)
        => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string CommandQuotedLiteral(string value)
        => "\"" + value
            .Replace("^", "^^", StringComparison.Ordinal)
            .Replace("%", "%%", StringComparison.Ordinal)
            .Replace("!", "^!", StringComparison.Ordinal)
            .Replace("\"", "^\"", StringComparison.Ordinal)
            + "\"";
}
