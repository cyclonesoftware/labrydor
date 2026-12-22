using System.Net;
using System.Net.Sockets;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// The SSRF guard for outbound HTTP. By default a request whose host resolves to a loopback, link-local,
/// private, or otherwise non-public address is blocked; an action must opt in with
/// <c>allowPrivateNetwork=true</c> to reach such a target. The check is pure so it can be tested with
/// supplied addresses rather than live DNS.
/// </summary>
public static class OutboundTargetGuard
{
    /// <summary>Returns an error message when the target is not permitted, or null when it is allowed.</summary>
    public static string? Validate(IReadOnlyList<IPAddress> addresses, bool allowPrivateNetwork)
    {
        if (allowPrivateNetwork)
        {
            return null;
        }

        if (addresses.Count == 0)
        {
            return "the target host did not resolve to any address";
        }

        foreach (IPAddress address in addresses)
        {
            if (IsNonPublic(address))
            {
                return "the target resolves to a private, loopback, or link-local address; set allowPrivateNetwork=true to permit it";
            }
        }

        return null;
    }

    public static bool IsNonPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.None))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes[0] == 0
                || bytes[0] == 10
                || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) // CGNAT 100.64.0.0/10
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254) // link-local / cloud metadata
                || bytes[0] == 127;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Unique local addresses (fc00::/7) are identified by the top 7 bits of the first byte.
            bool isUniqueLocal = (address.GetAddressBytes()[0] & 0xFE) == 0xFC;
            return address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal
                || address.IsIPv6Multicast
                || isUniqueLocal;
        }

        return false;
    }
}
