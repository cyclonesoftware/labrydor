using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Executes an administrator-defined command through the platform shell. Event-derived path tokens are
/// blocked by default because this mode intentionally hands script content to the shell.
/// </summary>
public sealed class ExecuteCommandActionExecutor : IWorkflowActionExecutor
{
    private readonly ExternalProcessLauncher _launcher;

    public ExecuteCommandActionExecutor()
        : this(new ExternalProcessLauncher())
    {
    }

    internal ExecuteCommandActionExecutor(ExternalProcessLauncher launcher)
    {
        _launcher = launcher;
    }

    public WorkflowActionKind Kind => WorkflowActionKind.ExecuteCommand;

    public async Task<WorkflowActionResult> ExecuteAsync(
        WorkflowActionContext context,
        CancellationToken cancellationToken)
    {
        string? command = ProcessActionParameters.Get(context.Action, ProcessActionParameters.Command);
        if (command is null)
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                "A command parameter is required.");
        }

        if (ProcessActionSupport.PrepareCommandScript(context, command, out string preparedCommand, out IReadOnlyDictionary<string, string> scriptVariables) is { } commandError)
        {
            return commandError;
        }

        string executable = ProcessActionParameters.Get(context.Action, ProcessActionParameters.ShellExecutable)
            ?? DefaultShellExecutable();
        IReadOnlyList<string> arguments = BuildShellArguments(preparedCommand);
        string? rawArguments = OperatingSystem.IsWindows() ? BuildCmdCommandLine(preparedCommand) : null;

        if (ProcessActionSupport.BuildCommonRequest(context, executable, arguments, out ExternalProcessLaunchRequest request, scriptVariables, rawArguments) is { } requestError)
        {
            return requestError;
        }

        return await ProcessActionSupport
            .RunWithTimeoutAsync(_launcher, request, context, cancellationToken)
            .ConfigureAwait(false);
    }

    private static string DefaultShellExecutable()
        => OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";

    /// <summary>
    /// cmd.exe /S strips exactly the first and last quote and runs the remainder verbatim, so the command keeps
    /// the administrator's own quoting. Passing it through ArgumentList would rewrite inner quotes as \".
    /// </summary>
    private static string BuildCmdCommandLine(string command)
        => "/D /S /C \"" + command + "\"";

    private static IReadOnlyList<string> BuildShellArguments(string command)
        => OperatingSystem.IsWindows()
            ? ["/D", "/S", "/C", command]
            : ["-c", command];
}
