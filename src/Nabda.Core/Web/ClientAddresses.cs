using System;
using System.Net;
using System.Net.Sockets;

namespace Nabda.Web;

/// <summary>What request limits count a client address as.</summary>
public static class ClientAddresses
{
    /// <summary>Shared by every request whose address is not known.</summary>
    public const string Unknown = "unknown";

    public static string GetKey(string address)
    {
        return GetKey(IPAddress.TryParse(address, out var parsed) ? parsed : null);
    }

    public static string GetKey(IPAddress address)
    {
        if (address == null)
        {
            return Unknown;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4().ToString();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        // One client usually holds a whole /64, so the last 64 bits are ignored
        return GetPrefix(address, 8);
    }

    /// <summary>The /48 of an IPv6 address, which one client can hold too, or null for every other address.</summary>
    public static string GetNetwork(string address)
    {
        return IPAddress.TryParse(address, out var parsed) &&
            parsed.AddressFamily == AddressFamily.InterNetworkV6 && !parsed.IsIPv4MappedToIPv6
                ? GetPrefix(parsed, 6)
                : null;
    }

    private static string GetPrefix(IPAddress address, int length)
    {
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, length, bytes.Length - length);
        return $"{new IPAddress(bytes)}/{length * 8}";
    }
}
