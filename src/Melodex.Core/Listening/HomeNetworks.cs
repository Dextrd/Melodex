using System.Net;
using System.Net.Sockets;
using Melodex.Client;

namespace Melodex.Core.Listening;

/// <summary>
/// Whether a request comes from home (#376), for the quality songs are sent in. Home is a private address (192.168.x.x,
/// 10.x.x.x, 172.16–31.x.x, this machine, or their IPv6 kin), or one of the networks Playback adds. Behind a proxy on a
/// private address, such as one in front of Melodex on the same server, the address it says it's passing on is the one
/// that counts; a request straight from the internet can't claim to be from home that way.
/// </summary>
public static class HomeNetworks
{
    /// <summary>The address the request comes from, past any proxies on private addresses.</summary>
    public static IPAddress? ClientOf(HttpContext http)
    {
        var address = Plain(http.Connection.RemoteIpAddress);
        if (address is null || !IsPrivate(address))
            return address;
        // Read from the last hop back: each proxy adds the address it heard from. The first that isn't private is the
        // client; if they all are, the first is.
        var forwarded = http.Request.Headers["X-Forwarded-For"].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = forwarded.Length - 1; i >= 0; i--)
        {
            if (!IPAddress.TryParse(forwarded[i], out var hop))
                return address;
            address = Plain(hop)!;
            if (!IsPrivate(address))
                return address;
        }
        return address;
    }

    /// <summary>
    /// Whether the request comes from home. One with no address at all comes from within the server itself (in-process, or
    /// over a local socket), so it's home too.
    /// </summary>
    public static bool IsHome(HttpContext http, string? extra) => ClientOf(http) is not { } address || IsHome(address, extra);

    public static bool IsHome(IPAddress address, string? extra) =>
        IsPrivate(address) || Parse(extra).Any(network => network.Contains(address));

    /// <summary>
    /// The bitrate a song is sent at, in Opus, for this request; null for the file as it is. Asked for outright with
    /// <c>q</c> (<c>original</c>, or <c>opus160</c> and the like), it's that; otherwise the server chooses from Playback's
    /// settings: by <c>network</c> (<c>cellular</c> for mobile data, where the app knows), and whether the request comes
    /// from home.
    /// </summary>
    public static int? KbpsFor(HttpContext http, PlaybackSettings settings, string? q, string? network)
    {
        if (string.Equals(q, "original", StringComparison.OrdinalIgnoreCase))
            return null;
        if (StreamQualities.Parse(q) is { } asked)
            return asked;
        return StreamQualities.For(settings, IsHome(http, settings.HomeNetworks), network).Kbps();
    }

    /// <summary>The first entry that isn't an address or a network, if any.</summary>
    public static string? Invalid(string? text) =>
        Entries(text).FirstOrDefault(entry => TryParse(entry) is null);

    private static IPAddress? Plain(IPAddress? address) => address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;

    private static readonly IPNetwork[] Private =
    [
        IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16"), IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"), IPNetwork.Parse("::1/128"), IPNetwork.Parse("fc00::/7"), IPNetwork.Parse("fe80::/10"),
    ];

    private static bool IsPrivate(IPAddress address) => Private.Any(network => network.Contains(address));

    private static IEnumerable<string> Entries(string? text) =>
        (text ?? "").Split([',', '\n', '\r', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IEnumerable<IPNetwork> Parse(string? text) => Entries(text).Select(TryParse).OfType<IPNetwork>();

    private static IPNetwork? TryParse(string entry)
    {
        if (IPNetwork.TryParse(entry, out var network))
            return network;
        return IPAddress.TryParse(entry, out var address)
            ? new IPNetwork(address, address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128)
            : null;
    }
}
