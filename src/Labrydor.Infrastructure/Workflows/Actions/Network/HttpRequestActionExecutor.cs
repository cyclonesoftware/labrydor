using System.Net;
using System.Net.Sockets;
using System.Text;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Performs an HTTP/HTTPS request. Only http and https schemes are allowed; the target is validated by the
/// <see cref="OutboundTargetGuard"/> (SSRF-sensitive, opt-in for private networks) and connections are
/// pinned to the validated addresses to prevent DNS rebinding; redirects are never auto-followed; and
/// credentials come from secret references and are redacted from results. 2xx is success, 5xx/408/429/timeouts
/// are retryable, and other 4xx are permanent.
/// </summary>
public sealed class HttpRequestActionExecutor : IWorkflowActionExecutor
{
    private readonly ISecretStore _secretStore;
    private readonly IHostAddressResolver _addressResolver;
    private readonly HttpMessageHandler? _handler;

    public HttpRequestActionExecutor(
        ISecretStore secretStore,
        IHostAddressResolver addressResolver)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _addressResolver = addressResolver ?? throw new ArgumentNullException(nameof(addressResolver));
        _handler = null;
    }

    public HttpRequestActionExecutor(
        ISecretStore secretStore,
        IHostAddressResolver addressResolver,
        HttpMessageHandler handler)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _addressResolver = addressResolver ?? throw new ArgumentNullException(nameof(addressResolver));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public WorkflowActionKind Kind => WorkflowActionKind.HttpRequest;

    public async Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        string? rawUrl = NetworkActionParameters.Get(context.Action, NetworkActionParameters.Url);
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidParameters, "A 'url' parameter is required.");
        }

        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri? uri))
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidUrl, "The 'url' is not a valid absolute URI.");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.SchemeNotAllowed, $"Scheme '{uri.Scheme}' is not allowed; use http or https.");
        }

        bool allowPrivate = NetworkActionParameters.GetBool(context.Action, NetworkActionParameters.AllowPrivateNetwork, false);

        IReadOnlyList<IPAddress> addresses;
        try
        {
            addresses = await _addressResolver.ResolveAsync(uri.Host, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.DnsFailure, $"Could not resolve '{uri.Host}': {exception.Message}");
        }

        if (OutboundTargetGuard.Validate(addresses, allowPrivate) is { } blockReason)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.BlockedTarget, blockReason);
        }

        NetworkSecretResolver secrets = new(_secretStore);
        (string? authorization, string? authError) = await secrets
            .ResolveAsync(NetworkActionParameters.Get(context.Action, NetworkActionParameters.AuthorizationSecret), treatAsSecret: true, cancellationToken)
            .ConfigureAwait(false);
        if (authError is not null)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.SecretMissing, authError);
        }

        SecretRedactor redactor = secrets.CreateRedactor();

        using HttpRequestMessage request = BuildRequest(context, uri, authorization);
        int timeoutSeconds = NetworkActionParameters.GetInt(context.Action, NetworkActionParameters.TimeoutSeconds, 30);

        bool disposeHandler = _handler is null;
        HttpMessageHandler effectiveHandler = _handler ?? CreatePinnedHandler(addresses);

        using HttpClient client = new(effectiveHandler, disposeHandler: disposeHandler)
        {
            Timeout = TimeSpan.FromSeconds(timeoutSeconds)
        };

        try
        {
            using HttpResponseMessage response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            return MapResponse(response);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.TimedOut, $"Request exceeded {timeoutSeconds}s timeout.");
        }
        catch (HttpRequestException exception)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.TransportError, redactor.Redact(exception.Message));
        }
    }

    internal static HttpMessageHandler CreatePinnedHandler(IReadOnlyList<IPAddress> addresses)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectCallback = async (connectionContext, ct) =>
            {
                Exception? lastException = null;
                foreach (IPAddress address in addresses)
                {
                    Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true
                    };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, connectionContext.DnsEndPoint.Port), ct)
                            .ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        socket.Dispose();
                        lastException = ex;
                    }
                }

                throw lastException ?? new HttpRequestException(
                    $"Could not connect to any validated address for '{connectionContext.DnsEndPoint.Host}'.");
            }
        };
    }

    private static HttpRequestMessage BuildRequest(WorkflowActionContext context, Uri uri, string? authorization)
    {
        string method = NetworkActionParameters.Get(context.Action, NetworkActionParameters.Method) ?? "GET";
        HttpRequestMessage request = new(new HttpMethod(method.ToUpperInvariant()), uri);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", context.AttemptToken);
        request.Headers.TryAddWithoutValidation("X-Labrydor-Attempt", context.Attempt.ToString(System.Globalization.CultureInfo.InvariantCulture));

        string? body = NetworkActionParameters.Get(context.Action, NetworkActionParameters.Body);
        if (body is not null)
        {
            string contentType = NetworkActionParameters.Get(context.Action, NetworkActionParameters.ContentType) ?? "application/json";
            request.Content = new StringContent(body, Encoding.UTF8, contentType);
        }

        if (!string.IsNullOrEmpty(authorization))
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        foreach (KeyValuePair<string, string> parameter in context.Action.Parameters)
        {
            if (parameter.Key.StartsWith(NetworkActionParameters.HeaderPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string headerName = parameter.Key[NetworkActionParameters.HeaderPrefix.Length..];
                request.Headers.TryAddWithoutValidation(headerName, parameter.Value);
            }
        }

        return request;
    }

    private static WorkflowActionResult MapResponse(HttpResponseMessage response)
    {
        int status = (int)response.StatusCode;
        string code = $"Http{status}";

        if (response.IsSuccessStatusCode)
        {
            return WorkflowActionResult.Succeeded(code, $"HTTP {status} {response.ReasonPhrase}.");
        }

        if (status is >= 300 and < 400)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.RedirectNotFollowed,
                $"HTTP {status}: redirects are not followed. Location: {response.Headers.Location}");
        }

        if (status is 408 or 429 or >= 500)
        {
            return WorkflowActionResult.Retryable(code, $"HTTP {status} {response.ReasonPhrase}.");
        }

        return WorkflowActionResult.Permanent(code, $"HTTP {status} {response.ReasonPhrase}.");
    }
}
