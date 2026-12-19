using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Labrydor.Application.Security;
using Labrydor.Application.Snmp;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Microsoft.Extensions.Logging;

namespace Labrydor.Infrastructure.Snmp;

/// <summary>
/// Local SNMP polling listener for SNMPv2c (and SNMPv3 when a user is configured). GET and GETNEXT
/// are answered from <see cref="ISnmpMetricSource"/>. Community strings and v3 secrets are never logged.
/// </summary>
public sealed class SharpSnmpAgent : ISnmpAgent
{
    private readonly SnmpOptions _options;
    private readonly ISnmpMetricSource _metrics;
    private readonly ISecretStore _secretStore;
    private readonly ILogger<SharpSnmpAgent> _logger;
    private readonly object _gate = new();
    private CancellationTokenSource? _runCts;
    private Task? _loop;
    private UdpClient? _udp;

    public SharpSnmpAgent(
        SnmpOptions options,
        ISnmpMetricSource metrics,
        ISecretStore secretStore,
        ILogger<SharpSnmpAgent> logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return Task.CompletedTask;
        }

        if (_options.ListenPort < 1024 && !_options.AllowPrivilegedPort)
        {
            _logger.LogWarning(
                "SNMP listener not started: UDP port {Port} is privileged. Set Snmp:AllowPrivilegedPort to true only when the process may bind that port.",
                _options.ListenPort);
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            if (_loop is not null)
            {
                return Task.CompletedTask;
            }

            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, _options.ListenPort));
            _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _loop = RunAsync(_udp, _runCts.Token);
        }

        _logger.LogInformation("SNMP agent listening on UDP port {Port}", _options.ListenPort);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Task? loop;
        lock (_gate)
        {
            loop = _loop;
            _runCts?.Cancel();
            _udp?.Dispose();
            _udp = null;
            _loop = null;
        }

        if (loop is not null)
        {
            try
            {
                await loop.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
            }
        }

        _runCts?.Dispose();
        _runCts = null;
    }

    private async Task RunAsync(UdpClient udp, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException or OperationCanceledException)
            {
                return;
            }

            try
            {
                await HandleDatagramAsync(udp, received, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Failed to handle SNMP request from {Endpoint}", received.RemoteEndPoint);
            }
        }
    }

    private async Task HandleDatagramAsync(UdpClient udp, UdpReceiveResult received, CancellationToken cancellationToken)
    {
        UserRegistry users = await CreateUserRegistryAsync(cancellationToken).ConfigureAwait(false);
        IList<ISnmpMessage> messages = MessageFactory.ParseMessages(received.Buffer, users);
        if (messages.Count == 0)
        {
            return;
        }

        ISnmpMessage message = messages[0];
        ISnmpPdu pdu = message.Pdu();
        if (pdu.TypeCode is not SnmpType.GetRequestPdu and not SnmpType.GetNextRequestPdu)
        {
            return;
        }

        if (message.Version == VersionCode.V3)
        {
            if (_options.Version != SnmpVersionKind.V3)
            {
                return;
            }
        }
        else if (!await CommunityMatchesAsync(message, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        IReadOnlyList<SnmpMetricValue> metrics = await _metrics.GetMetricsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> requested = pdu.Variables.Select(variable => variable.Id.ToString()).ToList();
        IReadOnlyList<SnmpVarBind> binds = pdu.TypeCode == SnmpType.GetNextRequestPdu
            ? SnmpResponseComposer.ComposeGetNext(requested, metrics)
            : SnmpResponseComposer.ComposeGet(requested, metrics);

        List<Variable> responseVariables = binds.Select(ToVariable).ToList();
        ISnmpMessage response = CreateResponse(message, pdu, responseVariables);

        byte[] bytes = response.ToBytes();
        await udp.SendAsync(bytes, received.RemoteEndPoint, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> CommunityMatchesAsync(ISnmpMessage message, CancellationToken cancellationToken)
    {
        string? expected = await ResolveSecretAsync(_options.CommunitySecret, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(expected))
        {
            return false;
        }

        byte[] actualBytes = System.Text.Encoding.UTF8.GetBytes(message.Parameters.UserName.ToString());
        byte[] expectedBytes = System.Text.Encoding.UTF8.GetBytes(expected);
        if (actualBytes.Length != expectedBytes.Length)
        {
            CryptographicOperations.FixedTimeEquals(expectedBytes, expectedBytes);
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    private async Task<UserRegistry> CreateUserRegistryAsync(CancellationToken cancellationToken)
    {
        UserRegistry registry = new();
        if (_options.Version != SnmpVersionKind.V3 || string.IsNullOrWhiteSpace(_options.V3User))
        {
            return registry;
        }

        string? authSecret = await ResolveSecretAsync(_options.V3AuthSecret, cancellationToken).ConfigureAwait(false);
        string? privSecret = await ResolveSecretAsync(_options.V3PrivSecret, cancellationToken).ConfigureAwait(false);
        IPrivacyProvider privacy = SharpSnmpTrapSender.CreatePrivacyProvider(
            _options.V3AuthProtocol,
            _options.V3PrivProtocol,
            authSecret,
            privSecret);
        registry.Add(new OctetString(_options.V3User), privacy);
        return registry;
    }

    private async Task<string?> ResolveSecretAsync(string? reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        if (SecretReference.TryParse(reference, out SecretReference parsed))
        {
            return await _secretStore.GetAsync(parsed.Name, cancellationToken).ConfigureAwait(false);
        }

        return reference;
    }

    private static ISnmpMessage CreateResponse(ISnmpMessage request, ISnmpPdu pdu, IList<Variable> variables)
    {
        if (request.Version == VersionCode.V3)
        {
            return new ResponseMessage(
                request.Version,
                request.Header,
                request.Parameters,
                new Scope(new ResponsePdu(pdu.RequestId.ToInt32(), ErrorCode.NoError, 0, variables)),
                DefaultPrivacyProvider.DefaultPair,
                needAuthentication: false,
                length: null!);
        }

        return new ResponseMessage(
            pdu.RequestId.ToInt32(),
            request.Version,
            request.Parameters.UserName,
            ErrorCode.NoError,
            0,
            variables);
    }

    private static Variable ToVariable(SnmpVarBind bind)
    {
        ISnmpData data = bind.Value switch
        {
            SnmpResponseComposer.NoSuchObject => new NoSuchObject(),
            "endOfMibView" => new EndOfMibView(),
            _ => bind.Type switch
            {
                SnmpValueType.Integer => new Integer32(int.TryParse(bind.Value, out int integer) ? integer : 0),
                SnmpValueType.Gauge => new Gauge32(uint.TryParse(bind.Value, out uint gauge) ? gauge : 0),
                SnmpValueType.Counter => new Counter32(uint.TryParse(bind.Value, out uint counter) ? counter : 0),
                SnmpValueType.TimeTicks => new TimeTicks(uint.TryParse(bind.Value, out uint ticks) ? ticks : 0),
                SnmpValueType.ObjectIdentifier => new ObjectIdentifier(bind.Value),
                _ => new OctetString(bind.Value)
            }
        };

        return new Variable(new ObjectIdentifier(bind.Oid), data);
    }
}
