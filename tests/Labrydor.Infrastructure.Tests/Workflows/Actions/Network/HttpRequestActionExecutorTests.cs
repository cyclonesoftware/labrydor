using System.Net;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions.Network;

public sealed class HttpRequestActionExecutorTests
{
    private static readonly string WatchRoot = Path.Combine(Path.GetTempPath(), "watch");

    [Fact]
    public async Task SuccessfulResponseSucceeds()
    {
        FakeHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        HttpRequestActionExecutor executor = new(new InMemorySecretStore(), new FakeHostAddressResolver("93.184.216.34"), handler);

        WorkflowActionResult result = await Execute(executor, ("url", "https://example.com/hook"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("Http200", result.ResultCode);
        Assert.Equal("test-token", handler.LastRequest!.Headers.GetValues("Idempotency-Key").Single());
    }

    [Fact]
    public async Task PrivateTargetIsBlockedByDefaultAndAllowedWhenOptedIn()
    {
        FakeHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        HttpRequestActionExecutor executor = new(new InMemorySecretStore(), new FakeHostAddressResolver("127.0.0.1"), handler);

        WorkflowActionResult blocked = await Execute(executor, ("url", "http://localhost:9000/x"));
        Assert.Equal("BlockedTarget", blocked.ResultCode);
        Assert.Equal(WorkflowActionOutcome.PermanentFailure, blocked.Outcome);

        WorkflowActionResult allowed = await Execute(executor,
            ("url", "http://localhost:9000/x"),
            ("allowPrivateNetwork", "true"));
        Assert.Equal(WorkflowActionOutcome.Succeeded, allowed.Outcome);
    }

    [Fact]
    public async Task NonHttpSchemeIsRejected()
    {
        HttpRequestActionExecutor executor = new(
            new InMemorySecretStore(),
            new FakeHostAddressResolver("93.184.216.34"),
            new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        WorkflowActionResult result = await Execute(executor, ("url", "file:///etc/passwd"));
        Assert.Equal("SchemeNotAllowed", result.ResultCode);
    }

    [Fact]
    public async Task RedirectIsNotFollowed()
    {
        HttpResponseMessage redirect = new(HttpStatusCode.Found);
        redirect.Headers.Location = new Uri("https://elsewhere.example/x");
        HttpRequestActionExecutor executor = new(
            new InMemorySecretStore(),
            new FakeHostAddressResolver("93.184.216.34"),
            new FakeHttpMessageHandler(_ => redirect));

        WorkflowActionResult result = await Execute(executor, ("url", "https://example.com/x"));
        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("RedirectNotFollowed", result.ResultCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, WorkflowActionOutcome.RetryableFailure)]
    [InlineData(HttpStatusCode.TooManyRequests, WorkflowActionOutcome.RetryableFailure)]
    [InlineData(HttpStatusCode.BadRequest, WorkflowActionOutcome.PermanentFailure)]
    public async Task StatusCodesMapToRetryability(HttpStatusCode status, WorkflowActionOutcome expected)
    {
        HttpRequestActionExecutor executor = new(
            new InMemorySecretStore(),
            new FakeHostAddressResolver("93.184.216.34"),
            new FakeHttpMessageHandler(_ => new HttpResponseMessage(status)));

        WorkflowActionResult result = await Execute(executor, ("url", "https://example.com/x"));
        Assert.Equal(expected, result.Outcome);
    }

    [Fact]
    public async Task AuthorizationSecretIsResolvedAndSentAsHeader()
    {
        InMemorySecretStore secrets = new InMemorySecretStore().Add("api-token", "Bearer s3cr3t");
        FakeHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        HttpRequestActionExecutor executor = new(secrets, new FakeHostAddressResolver("93.184.216.34"), handler);

        await Execute(executor,
            ("url", "https://example.com/x"),
            ("authorizationSecret", "secret://api-token"));

        Assert.True(handler.LastRequest!.Headers.TryGetValues("Authorization", out IEnumerable<string>? values));
        Assert.Equal("Bearer s3cr3t", values!.Single());
    }

    [Fact]
    public async Task MissingSecretFailsPermanently()
    {
        HttpRequestActionExecutor executor = new(
            new InMemorySecretStore(),
            new FakeHostAddressResolver("93.184.216.34"),
            new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        WorkflowActionResult result = await Execute(executor,
            ("url", "https://example.com/x"),
            ("authorizationSecret", "secret://does-not-exist"));

        Assert.Equal("SecretMissing", result.ResultCode);
    }

    [Theory]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("::ffff:192.168.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    public async Task NonPublicAndMappedIpv6TargetsAreBlockedByDefault(string ipAddress)
    {
        FakeHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK));
        HttpRequestActionExecutor executor = new(new InMemorySecretStore(), new FakeHostAddressResolver(ipAddress), handler);

        WorkflowActionResult blocked = await Execute(executor, ("url", "http://rebind.example/hook"));
        Assert.Equal("BlockedTarget", blocked.ResultCode);
        Assert.Equal(WorkflowActionOutcome.PermanentFailure, blocked.Outcome);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task PinnedHandlerConnectsToValidatedAddressWithoutReResolvingDns()
    {
        using System.Net.Sockets.TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Task acceptTask = Task.Run(async () =>
        {
            using System.Net.Sockets.TcpClient client = await listener.AcceptTcpClientAsync();
            using System.Net.Sockets.NetworkStream stream = client.GetStream();
            byte[] buffer = new byte[1024];
            _ = await stream.ReadAsync(buffer);
            byte[] response = "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
            await stream.WriteAsync(response);
        });

        // Hostname does not resolve in real DNS; ConnectCallback must use the pinned Loopback address.
        HttpRequestActionExecutor executor = new(
            new InMemorySecretStore(),
            new FakeHostAddressResolver("127.0.0.1"));

        WorkflowActionResult result = await Execute(executor,
            ("url", $"http://nonexistent.invalid:{port}/hook"),
            ("allowPrivateNetwork", "true"));

        await acceptTask;
        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("Http200", result.ResultCode);
    }

    private static Task<WorkflowActionResult> Execute(HttpRequestActionExecutor executor, params (string, string)[] parameters)
        => executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.HttpRequest, WatchRoot, Path.Combine(WatchRoot, "a.json"), parameters),
            CancellationToken.None);
}
