using System.Net;
using Labrydor.Application.Events;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions.Network;

internal static class NetworkActionTestSupport
{
    public static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    public static WorkflowActionContext Context(
        WorkflowActionKind kind,
        string watchRoot,
        string triggerPath,
        params (string Key, string Value)[] parameters)
    {
        Dictionary<string, string> map = parameters.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        WorkflowActionDefinition action = new(WorkflowActionId.New(), 1, "action", kind, map);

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

        return new WorkflowActionContext(
            WorkflowExecutionId.New(),
            WorkflowId.New(),
            trigger.WatchId,
            watchRoot,
            action,
            trigger,
            Attempt: 1,
            AttemptToken: "test-token");
    }
}

internal sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _secrets = new(StringComparer.Ordinal);

    public InMemorySecretStore Add(string name, string value)
    {
        _secrets[name] = value;
        return this;
    }

    public Task<string?> GetAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(_secrets.TryGetValue(name, out string? value) ? value : null);

    public Task SetAsync(string name, string value, CancellationToken cancellationToken)
    {
        _secrets[name] = value;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(_secrets.Remove(name));

    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<string>>(_secrets.Keys.ToList());
}

internal sealed class FakeHostAddressResolver : IHostAddressResolver
{
    private readonly IReadOnlyList<IPAddress> _addresses;

    public FakeHostAddressResolver(params string[] addresses)
    {
        _addresses = addresses.Select(IPAddress.Parse).ToList();
    }

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
        => Task.FromResult(_addresses);
}

internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    public HttpRequestMessage? LastRequest { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Task.FromResult(_responder(request));
    }
}

internal sealed class FakeEmailSender : IEmailSender
{
    private readonly Exception? _failWith;

    public FakeEmailSender(Exception? failWith = null)
    {
        _failWith = failWith;
    }

    public EmailRequest? LastRequest { get; private set; }

    public Task SendAsync(EmailRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return _failWith is null ? Task.CompletedTask : Task.FromException(_failWith);
    }
}

internal sealed class FakeSftpTransferClient : ISftpTransferClient
{
    private readonly Exception? _failWith;

    public FakeSftpTransferClient(Exception? failWith = null)
    {
        _failWith = failWith;
    }

    public SftpRequest? LastRequest { get; private set; }

    public Task TransferAsync(SftpRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return _failWith is null ? Task.CompletedTask : Task.FromException(_failWith);
    }
}

internal sealed class RecordingStructuredLogSink : IStructuredLogSink
{
    public List<StructuredLogEntry> Entries { get; } = new();

    public void Write(StructuredLogEntry entry) => Entries.Add(entry);
}
