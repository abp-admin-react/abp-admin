using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace AbpAdmin.Http;

public static class SafeHttpUrl
{
    public static HttpClientHandler CreateNoRedirectPrimaryHandler()
        => new() { AllowAutoRedirect = false };

    public static async Task<string?> GetBlockedHostAsync(
        string url, IConfiguration configuration, string allowIntranetKey)
    {
        if (bool.TryParse(configuration[allowIntranetKey], out var allow) && allow)
        {
            return null;
        }

        return await GetBlockedHostAsync(url);
    }

    public static async Task<string?> GetBlockedHostAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        return await GetBlockedHostAsync(uri);
    }

    public static async Task<string?> GetBlockedHostAsync(Uri uri)
    {
        var host = uri.DnsSafeHost;
        if (IPAddress.TryParse(host, out var literal))
        {
            return IsBlockedAddress(literal) ? literal.ToString() : null;
        }

        IPAddress[] resolved;
        try
        {
            resolved = await Dns.GetHostAddressesAsync(host);
        }
        catch (SocketException)
        {
            return null;
        }

        return resolved.FirstOrDefault(IsBlockedAddress)?.ToString();
    }

    public static bool IsBlockedAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var table = address.AddressFamily == AddressFamily.InterNetwork
            ? BlockedV4Networks
            : BlockedV6Networks;

        foreach (var (prefix, prefixLength) in table)
        {
            if (MatchesPrefix(address, prefix, prefixLength))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesPrefix(IPAddress address, IPAddress prefix, int prefixLength)
    {
        var addressBytes = address.GetAddressBytes();
        var prefixBytes = prefix.GetAddressBytes();

        var fullBytes = prefixLength / 8;
        var remainderBits = prefixLength % 8;
        for (var i = 0; i < fullBytes; i++)
        {
            if (addressBytes[i] != prefixBytes[i])
            {
                return false;
            }
        }

        if (remainderBits > 0)
        {
            var mask = (byte)(0xFF << (8 - remainderBits));
            if ((addressBytes[fullBytes] & mask) != (prefixBytes[fullBytes] & mask))
            {
                return false;
            }
        }

        return true;
    }

    private static readonly (IPAddress Prefix, int Length)[] BlockedV4Networks =
    {
        (IPAddress.Parse("0.0.0.0"), 8),
        (IPAddress.Parse("10.0.0.0"), 8),
        (IPAddress.Parse("100.64.0.0"), 10),
        (IPAddress.Parse("127.0.0.0"), 8),
        (IPAddress.Parse("169.254.0.0"), 16),
        (IPAddress.Parse("172.16.0.0"), 12),
        (IPAddress.Parse("192.0.0.0"), 24),
        (IPAddress.Parse("192.0.2.0"), 24),
        (IPAddress.Parse("192.168.0.0"), 16),
        (IPAddress.Parse("198.18.0.0"), 15),
        (IPAddress.Parse("198.51.100.0"), 24),
        (IPAddress.Parse("203.0.113.0"), 24),
        (IPAddress.Parse("224.0.0.0"), 4),
        (IPAddress.Parse("240.0.0.0"), 4),
    };

    private static readonly (IPAddress Prefix, int Length)[] BlockedV6Networks =
    {
        (IPAddress.Parse("::"), 128),
        (IPAddress.Parse("::1"), 128),
        (IPAddress.Parse("64:ff9b::"), 96),
        (IPAddress.Parse("100::"), 64),
        (IPAddress.Parse("2001:db8::"), 32),
        (IPAddress.Parse("fc00::"), 7),
        (IPAddress.Parse("fe80::"), 10),
        (IPAddress.Parse("ff00::"), 8),
    };
}
