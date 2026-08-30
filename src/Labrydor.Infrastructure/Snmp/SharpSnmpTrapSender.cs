using System.Net;
using System.Net.Sockets;
using Labrydor.Application.Security;
using Labrydor.Application.Snmp;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;
using Microsoft.Extensions.Logging;

namespace Labrydor.Infrastructure.Snmp;

/// <summary>
/// Sends SNMPv2c and SNMPv3 traps. Community strings and v3 secrets are resolved from the local
/// secret store and are never written to logs.
/// </summary>
public sealed class SharpSnmpTrapSender : ISnmpTrapSender
{
    private readonly SnmpOptions _options;
    private readonly ISecretStore _secretStore;
    private readonly ILogger<SharpSnmpTrapSender> _logger;

    public SharpSnmpTrapSender(
        SnmpOptions options,
        ISecretStore secretStore,
        ILogger<SharpSnmpTrapSender> logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task SendAsync(SnmpTrapRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        SnmpTrapDestination? destination = request.Destination;
        string? host = destination?.Host ?? _options.TrapHost;
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        int port = destination?.Port > 0 ? destination.Port : (_options.TrapPort > 0 ? _options.TrapPort : 162);
        SnmpVersionKind version = destination?.Version ?? _options.Version;

        IPAddress address = await ResolveAsync(host, cancellationToken).ConfigureAwait(false);
        IPEndPoint receiver = new(address, port);
        IList<Variable> variables = ToVariables(request);

        if (version == SnmpVersionKind.V3)
        {
            await SendV3Async(request, destination, receiver, variables, cancellationToken).ConfigureAwait(false);
            return;
        }

        string? community = await ResolveSecretAsync(
            destination?.CommunitySecret ?? _options.CommunitySecret,
            cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrEmpty(community))
        {
            throw new InvalidOperationException("An SNMP community secret is required to send v2c traps.");
        }

        await Messenger.SendTrapV2Async(
            Environment.TickCount,
            VersionCode.V2,
            receiver,
            new OctetString(community),
            new ObjectIdentifier(LabrydorMib.EnterpriseOid),
            0,
            variables).ConfigureAwait(false);

        _logger.LogInformation(
            "Sent SNMP trap {TrapName} to {Host}:{Port} for node {NodeName} watch {WatchId} workflow {WorkflowId} action {ActionId}",
            request.TrapName,
            host,
            port,
            request.NodeName,
            request.WatchId,
            request.WorkflowId,
            request.ActionId);
    }

    private async Task SendV3Async(
        SnmpTrapRequest request,
        SnmpTrapDestination? destination,
        IPEndPoint receiver,
        IList<Variable> variables,
        CancellationToken cancellationToken)
    {
        string? user = destination?.V3User ?? _options.V3User;
        if (string.IsNullOrWhiteSpace(user))
        {
            throw new InvalidOperationException("An SNMPv3 user is required to send v3 traps.");
        }

        string? authSecret = await ResolveSecretAsync(destination?.V3AuthSecret ?? _options.V3AuthSecret, cancellationToken)
            .ConfigureAwait(false);
        string? privSecret = await ResolveSecretAsync(destination?.V3PrivSecret ?? _options.V3PrivSecret, cancellationToken)
            .ConfigureAwait(false);

        string authProtocol = destination?.V3AuthProtocol ?? _options.V3AuthProtocol;
        string privProtocol = destination?.V3PrivProtocol ?? _options.V3PrivProtocol;
        IPrivacyProvider privacy = CreatePrivacyProvider(authProtocol, privProtocol, authSecret, privSecret);

        Discovery discovery = Messenger.GetNextDiscovery(SnmpType.TrapV2Pdu);
        ReportMessage report = await discovery.GetResponseAsync(receiver, cancellationToken).ConfigureAwait(false);
        OctetString engineId = report.Parameters.EngineId
            ?? throw new InvalidOperationException("SNMPv3 discovery did not return an engine id.");

        TrapV2Message message = new(
            VersionCode.V3,
            Messenger.NextMessageId,
            Messenger.NextRequestId,
            new OctetString(user),
            new ObjectIdentifier(LabrydorMib.EnterpriseOid),
            0,
            variables,
            privacy,
            Messenger.MaxMessageSize,
            engineId,
            report.Parameters.EngineBoots?.ToInt32() ?? 0,
            report.Parameters.EngineTime?.ToInt32() ?? 0);

        await message.SendAsync(receiver, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Sent SNMPv3 trap {TrapName} to {Host}:{Port} for node {NodeName} watch {WatchId}",
            request.TrapName,
            receiver.Address,
            receiver.Port,
            request.NodeName,
            request.WatchId);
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

    private static async Task<IPAddress> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out IPAddress? parsed))
        {
            return parsed;
        }

        IPAddress[] addresses = await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        IPAddress? address = addresses.FirstOrDefault(candidate => candidate.AddressFamily == AddressFamily.InterNetwork)
            ?? addresses.FirstOrDefault();

        if (address is null)
        {
            throw new InvalidOperationException($"Could not resolve SNMP trap host '{host}'.");
        }

        return address;
    }

    private static IList<Variable> ToVariables(SnmpTrapRequest request)
    {
        List<Variable> variables = new();
        foreach (SnmpVarBind bind in request.CreateVarBinds())
        {
            variables.Add(new Variable(new ObjectIdentifier(bind.Oid), ToData(bind)));
        }

        return variables;
    }

    private static ISnmpData ToData(SnmpVarBind bind) => bind.Type switch
    {
        SnmpValueType.Integer => new Integer32(ParseInt(bind.Value)),
        SnmpValueType.Gauge => new Gauge32(ParseUInt(bind.Value)),
        SnmpValueType.Counter => new Counter32(ParseUInt(bind.Value)),
        SnmpValueType.TimeTicks => new TimeTicks(ParseUInt(bind.Value)),
        SnmpValueType.ObjectIdentifier => new ObjectIdentifier(bind.Value),
        _ => new OctetString(bind.Value)
    };

    private static int ParseInt(string value) => int.TryParse(value, out int parsed) ? parsed : 0;

    private static uint ParseUInt(string value) => uint.TryParse(value, out uint parsed) ? parsed : 0;

    internal static IPrivacyProvider CreatePrivacyProvider(
        string? authProtocol,
        string? privProtocol,
        string? authSecret,
        string? privSecret)
    {
        if (string.IsNullOrEmpty(authSecret))
        {
            throw new InvalidOperationException("An SNMPv3 authentication secret is required.");
        }

        IAuthenticationProvider authentication = CreateAuthentication(authProtocol, authSecret);

        if (string.IsNullOrEmpty(privSecret))
        {
            return new DefaultPrivacyProvider(authentication);
        }

        OctetString priv = new(privSecret);
        return Normalize(privProtocol) switch
        {
            "AES256" => new AES256PrivacyProvider(priv, authentication),
            "AES192" => new AES192PrivacyProvider(priv, authentication),
            "AES" or "AES128" or "" => new AESPrivacyProvider(priv, authentication),
            _ => throw new InvalidOperationException("SNMPv3 privacy protocol must be AES, AES192, or AES256.")
        };
    }

    private static IAuthenticationProvider CreateAuthentication(string? protocol, string secret)
    {
        OctetString phrase = new(secret);
        return Normalize(protocol) switch
        {
            "SHA384" => new SHA384AuthenticationProvider(phrase),
            "SHA512" => new SHA512AuthenticationProvider(phrase),
            "SHA256" or "SHA" or "" => new SHA256AuthenticationProvider(phrase),
            _ => throw new InvalidOperationException("SNMPv3 authentication protocol must be SHA256, SHA384, or SHA512.")
        };
    }

    private static string Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpperInvariant();
}
