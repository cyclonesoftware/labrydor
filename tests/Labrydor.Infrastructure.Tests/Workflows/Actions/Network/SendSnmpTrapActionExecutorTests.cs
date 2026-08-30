using Labrydor.Application.Snmp;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions.Network;

public sealed class SendSnmpTrapActionExecutorTests : IDisposable
{
    private readonly string _watchRoot;

    public SendSnmpTrapActionExecutorTests()
    {
        _watchRoot = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_watchRoot);
    }

    [Fact]
    public async Task SendsTrapWithNodeWatchWorkflowActionPathAndError()
    {
        RecordingSnmpTrapSender sender = new();
        SendSnmpTrapActionExecutor executor = new(sender);
        string path = Path.Combine(_watchRoot, "order.csv");
        WorkflowActionContext context = NetworkActionTestSupport.Context(
            WorkflowActionKind.SendSnmpTrap,
            _watchRoot,
            path,
            ("host", "127.0.0.1"),
            ("port", "162"),
            ("error", "file stuck"),
            ("communitySecret", "secret://snmp-community"));

        WorkflowActionResult result = await executor.ExecuteAsync(context, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(NetworkActionResultCodes.TrapSent, result.ResultCode);
        SnmpTrapRequest trap = Assert.Single(sender.Requests);
        Assert.Equal(context.WatchId.ToString(), trap.WatchId);
        Assert.Equal(context.WorkflowId.ToString(), trap.WorkflowId);
        Assert.Equal(context.Action.Id.ToString(), trap.ActionId);
        Assert.Equal(path, trap.Path);
        Assert.Equal("file stuck", trap.Error);
        Assert.Equal("127.0.0.1", trap.Destination!.Host);
        Assert.Equal(162, trap.Destination.Port);
        Assert.DoesNotContain("secret://snmp-community", trap.Error ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains(trap.CreateVarBinds(), bind => bind.Oid == LabrydorMib.Trap.Path && bind.Value == path);
    }

    [Fact]
    public async Task MissingHostIsPermanent()
    {
        RecordingSnmpTrapSender sender = new();
        SendSnmpTrapActionExecutor executor = new(sender);
        WorkflowActionContext context = NetworkActionTestSupport.Context(
            WorkflowActionKind.SendSnmpTrap,
            _watchRoot,
            Path.Combine(_watchRoot, "a.csv"));

        WorkflowActionResult result = await executor.ExecuteAsync(context, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(NetworkActionResultCodes.TrapTargetMissing, result.ResultCode);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task TransportFailureIsRetryable()
    {
        RecordingSnmpTrapSender sender = new() { FailWith = new IOException("NMS unreachable") };
        SendSnmpTrapActionExecutor executor = new(sender);
        WorkflowActionContext context = NetworkActionTestSupport.Context(
            WorkflowActionKind.SendSnmpTrap,
            _watchRoot,
            Path.Combine(_watchRoot, "a.csv"),
            ("host", "nms.example.internal"));

        WorkflowActionResult result = await executor.ExecuteAsync(context, CancellationToken.None);

        Assert.Equal(WorkflowActionOutcome.RetryableFailure, result.Outcome);
        Assert.Equal(NetworkActionResultCodes.TrapSendFailed, result.ResultCode);
        Assert.DoesNotContain("secret", result.Message ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_watchRoot))
        {
            Directory.Delete(_watchRoot, recursive: true);
        }
    }

    private sealed class RecordingSnmpTrapSender : ISnmpTrapSender
    {
        public List<SnmpTrapRequest> Requests { get; } = new();

        public Exception? FailWith { get; init; }

        public Task SendAsync(SnmpTrapRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return FailWith is null ? Task.CompletedTask : Task.FromException(FailWith);
        }
    }
}
