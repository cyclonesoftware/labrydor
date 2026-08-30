using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Executes an administrator-defined PowerShell script. Filesystem event paths are never interpolated
/// into the script unless the action explicitly enables interpolation, in which case paths are emitted
/// as single-quoted PowerShell literals.
/// </summary>
public sealed class ExecutePowerShellActionExecutor : IWorkflowActionExecutor
{
    private readonly ExternalProcessLauncher _launcher;

    public ExecutePowerShellActionExecutor()
        : this(new ExternalProcessLauncher())
    {
    }

    internal ExecutePowerShellActionExecutor(ExternalProcessLauncher launcher)
    {
        _launcher = launcher;
    }

    public WorkflowActionKind Kind => WorkflowActionKind.ExecutePowerShell;

    public async Task<WorkflowActionResult> ExecuteAsync(
        WorkflowActionContext context,
        CancellationToken cancellationToken)
    {
        string? script = ProcessActionParameters.Get(context.Action, ProcessActionParameters.Script);
        if (script is null)
        {
            return WorkflowActionResult.Permanent(ProcessActionResultCodes.InvalidParameters,
                "A script parameter is required.");
        }

        if (ProcessActionSupport.PreparePowerShellScript(context, script, out string preparedScript) is { } scriptError)
        {
            return scriptError;
        }

        string executable = ProcessActionParameters.Get(context.Action, ProcessActionParameters.PowerShellExecutable)
            ?? DefaultPowerShellExecutable();
        IReadOnlyList<string> arguments = BuildPowerShellArguments(executable, preparedScript);

        if (ProcessActionSupport.BuildCommonRequest(context, executable, arguments, out ExternalProcessLaunchRequest request) is { } requestError)
        {
            return requestError;
        }

        return await ProcessActionSupport
            .RunWithTimeoutAsync(_launcher, request, context, cancellationToken)
            .ConfigureAwait(false);
    }

    private static string DefaultPowerShellExecutable()
        => OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh";

    private static IReadOnlyList<string> BuildPowerShellArguments(string executable, string script)
    {
        string fileName = Path.GetFileNameWithoutExtension(executable);
        if (fileName.Equals("powershell", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase))
        {
            return ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script];
        }

        return ["-NoProfile", "-NonInteractive", "-Command", script];
    }
}
