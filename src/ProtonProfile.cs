using System.Net;
using System.Net.Sockets;

namespace LinkTunnel;

internal sealed record ProtonProfile : WireGuardProfile
{
    public string DnsServer { get; init; } = "";
    public bool Ipv6Enabled { get; init; }

    internal bool HasIpv6() => AllowedIPs.Contains("::/0") && Addresses.Any(address => address.Contains(':'));

    public static ProtonProfile Parse(string text)
    {
        var (settings, peer) = ReadSections(text, strict: true);
        _ = Required(peer, "AllowedIPs");
        var profile = ParseFields<ProtonProfile>(settings, peer, defaultPort: null, defaultKeepalive: 25);
        if (!profile.AllowedIPs.Contains("0.0.0.0/0") || !profile.Addresses.Any(address => !address.Contains(':')))
            throw new FormatException(L.T("Use a Proton WireGuard config with a full IPv4 route."));

        var dns = SplitList(Required(settings, "DNS"))
            .Select(value => IPAddress.TryParse(value, out var address) ? address : null)
            .FirstOrDefault(address => address?.AddressFamily == AddressFamily.InterNetwork);
        if (dns is null || IPAddress.IsLoopback(dns) || dns.Equals(IPAddress.Any) || dns.Equals(IPAddress.Broadcast))
            throw InvalidField("DNS");
        return profile with { DnsServer = dns.ToString() };
    }
}
