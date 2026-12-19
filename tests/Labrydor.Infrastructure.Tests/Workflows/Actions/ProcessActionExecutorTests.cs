using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions;

public sealed class ProcessActionExecutorTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root;
    private readonly string _watch;

    public ProcessActionExecutorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "LabrydorProcessTests", Guid.NewGuid().ToString("N"));
        _watch = Path.Combine(_root, "watch");
        Directory.CreateDirectory(_watch);
    }

    [WindowsOnlyFact]
    public async Task ExecuteProcessPassesEventPathAsStructuredArgument()
    {
        string observed = Path.Combine(_root, "observed.txt");
        string injected = Path.Combine(_root, "injected.txt");
        string script = Path.Combine(_root, "capture.ps1");
        string eventPath = Path.Combine(_watch, "invoice'; New-Item -LiteralPath '" + injected + "'; '.csv");
        await File.WriteAllTextAsync(script, "Set-Content -LiteralPath $args[0] -Value $args[1]");

        WorkflowActionResult result = await Execute(
            new ExecuteProcessActionExecutor(),
            eventPath,
            (ProcessActionParameters.Executable, "powershell.exe"),
            (ProcessActionParameters.ArgumentPrefix + "0", "-NoProfile"),
            (ProcessActionParameters.ArgumentPrefix + "1", "-NonInteractive"),
            (ProcessActionParameters.ArgumentPrefix + "2", "-ExecutionPolicy"),
            (ProcessActionParameters.ArgumentPrefix + "3", "Bypass"),
            (ProcessActionParameters.ArgumentPrefix + "4", "-File"),
            (ProcessActionParameters.ArgumentPrefix + "5", script),
            (ProcessActionParameters.ArgumentPrefix + "6", observed),
            (ProcessActionParameters.ArgumentPrefix + "7", "{event.path}"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal(eventPath, (await File.ReadAllTextAsync(observed)).TrimEnd());
        Assert.False(File.Exists(injected));
    }

    [WindowsOnlyFact]
    public async Task ExecutePowerShellBlocksEventPathInterpolationByDefault()
    {
        WorkflowActionResult result = await Execute(
            new ExecutePowerShellActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (ProcessActionParameters.Script, "Write-Output {event.path}"));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("ScriptInterpolationBlocked", result.ResultCode);
    }

    [WindowsOnlyFact]
    public async Task ExecutePowerShellEscapesExplicitEventPathInterpolation()
    {
        string observed = Path.Combine(_root, "observed.txt");
        string injected = Path.Combine(_root, "injected.txt");
        string eventPath = Path.Combine(_watch, "invoice'; New-Item -LiteralPath '" + injected + "'; '.csv");
        string script = "Set-Content -LiteralPath '" + observed.Replace("'", "''", StringComparison.Ordinal) + "' -Value {event.path}";

        WorkflowActionResult result = await Execute(
            new ExecutePowerShellActionExecutor(),
            eventPath,
            (ProcessActionParameters.Script, script),
            (ProcessActionParameters.AllowEventPathInterpolation, "true"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal(eventPath, (await File.ReadAllTextAsync(observed)).TrimEnd());
        Assert.False(File.Exists(injected));
    }

    [WindowsOnlyFact]
    public async Task ExecutePowerShellInterpolationResistsTypographicQuoteInjection()
    {
        // PowerShell treats U+2018..U+201B as single quotes; NTFS allows them in file names.
        string observed = Path.Combine(_root, "observed.txt");
        string injected = Path.Combine(_root, "injected-typographic.txt");
        string eventPath = Path.Combine(_watch, "a\u2019; New-Item -ItemType File -Path " + injected + "; \u2018.csv");
        string script = "Set-Content -LiteralPath '" + observed.Replace("'", "''", StringComparison.Ordinal) + "' -Encoding UTF8 -Value {event.path}";

        WorkflowActionResult result = await Execute(
            new ExecutePowerShellActionExecutor(),
            eventPath,
            (ProcessActionParameters.Script, script),
            (ProcessActionParameters.AllowEventPathInterpolation, "true"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.False(File.Exists(injected));
        Assert.Equal(eventPath, (await File.ReadAllTextAsync(observed)).TrimEnd());
    }

    [WindowsOnlyFact]
    public async Task ExecuteCommandInterpolatesEventPathWithShellMetacharacters()
    {
        string observed = Path.Combine(_root, "observed.txt");
        string injected = Path.Combine(_root, "injected-cmd.txt");
        string eventPath = Path.Combine(_watch, "report & copy nul " + Path.GetFileName(injected) + " & ^ 100% (1).txt");
        await File.WriteAllTextAsync(eventPath, "payload");

        WorkflowActionResult result = await Execute(
            new ExecuteCommandActionExecutor(),
            eventPath,
            (ProcessActionParameters.Command, "type {event.path} > \"" + observed + "\""),
            (ProcessActionParameters.WorkingDirectory, _root),
            (ProcessActionParameters.AllowEventPathInterpolation, "true"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("payload", (await File.ReadAllTextAsync(observed)).TrimEnd());
        Assert.False(File.Exists(injected));
    }

    [WindowsOnlyFact]
    public async Task ExecuteCommandPreservesAdministratorQuotedArguments()
    {
        string source = Path.Combine(_root, "source with spaces.txt");
        string observed = Path.Combine(_root, "observed copy.txt");
        await File.WriteAllTextAsync(source, "quoted");

        WorkflowActionResult result = await Execute(
            new ExecuteCommandActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (ProcessActionParameters.Command, "copy /Y \"" + source + "\" \"" + observed + "\""));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("quoted", (await File.ReadAllTextAsync(observed)).TrimEnd());
    }

    [WindowsOnlyFact]
    public async Task ExecuteCommandBlocksEventPathInterpolationByDefault()
    {
        WorkflowActionResult result = await Execute(
            new ExecuteCommandActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (ProcessActionParameters.Command, "echo {event.path}"));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("ScriptInterpolationBlocked", result.ResultCode);
    }

    [WindowsOnlyFact]
    public async Task ProcessOutputIsLimitedAndRedacted()
    {
        const string secret = "super-secret-value";
        string command = "Write-Output $env:LAB_SECRET; Write-Output 'abcdefghijklmnopqrstuvwxyz'";

        WorkflowActionResult result = await Execute(
            new ExecuteProcessActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (ProcessActionParameters.Executable, "powershell.exe"),
            (ProcessActionParameters.ArgumentPrefix + "0", "-NoProfile"),
            (ProcessActionParameters.ArgumentPrefix + "1", "-NonInteractive"),
            (ProcessActionParameters.ArgumentPrefix + "2", "-ExecutionPolicy"),
            (ProcessActionParameters.ArgumentPrefix + "3", "Bypass"),
            (ProcessActionParameters.ArgumentPrefix + "4", "-Command"),
            (ProcessActionParameters.ArgumentPrefix + "5", command),
            (ProcessActionParameters.EnvironmentPrefix + "LAB_SECRET", secret),
            (ProcessActionParameters.OutputLimitChars, "28"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.NotNull(result.Message);
        Assert.DoesNotContain(secret, result.Message, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", result.Message, StringComparison.Ordinal);
        Assert.Contains("truncated", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [WindowsOnlyFact]
    public async Task ExecutePowerShellTimeoutTerminatesLongRunningProcess()
    {
        WorkflowActionResult result = await Execute(
            new ExecutePowerShellActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (ProcessActionParameters.Script, "Start-Sleep -Seconds 30"),
            (ProcessActionParameters.TimeoutMilliseconds, "100"));

        Assert.Equal(WorkflowActionOutcome.RetryableFailure, result.Outcome);
        Assert.Equal("TimedOut", result.ResultCode);
    }

    private Task<WorkflowActionResult> Execute(
        IWorkflowActionExecutor executor,
        string triggerPath,
        params (string Key, string Value)[] parameters)
    {
        Dictionary<string, string> map = parameters.ToDictionary(p => p.Key, p => p.Value);
        WorkflowActionDefinition action = new(WorkflowActionId.New(), 1, "action", executor.Kind, map);

        LogicalFilesystemEvent trigger = new(
            LogicalFilesystemEventId.New(),
            null,
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            triggerPath,
            null,
            Now,
            Now,
            LogicalFilesystemEventStatus.Ready,
            "key");

        WorkflowActionContext context = new(
            WorkflowExecutionId.New(),
            WorkflowId.New(),
            trigger.WatchId,
            _watch,
            action,
            trigger,
            Attempt: 1);

        return executor.ExecuteAsync(context, CancellationToken.None);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}

public sealed class WindowsOnlyFactAttribute : FactAttribute
{
    public WindowsOnlyFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Process action tests exercise the Windows PowerShell/CMD action surface.";
        }
    }
}
