using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace LinkTunnel;

internal abstract record WireGuardProfile
{
    public string PrivateKey { get; init; } = "";
    public string[] Addresses { get; init; } = [];
    public string PeerPublicKey { get; init; } = "";
    public string? PresharedKey { get; init; }
    public string Endpoint { get; init; } = "";
    public string[] AllowedIPs { get; init; } = ["0.0.0.0/0", "::/0"];
    public int Mtu { get; init; } = 1280;
    public int Keepalive { get; init; } = 25;
    public int[]? Reserved { get; init; }

    public sealed override string ToString() => GetType().Name;

    internal bool HasRequiredFields() => !string.IsNullOrWhiteSpace(PrivateKey)
        && !string.IsNullOrWhiteSpace(PeerPublicKey) && !string.IsNullOrWhiteSpace(Endpoint)
        && Addresses is { Length: > 0 } && AllowedIPs is { Length: > 0 };

    internal (string Host, int Port) GetEndpoint()
    {
        var index = Endpoint.LastIndexOf(':');
        return (Endpoint[..index].Trim('[', ']'), int.Parse(Endpoint[(index + 1)..], CultureInfo.InvariantCulture));
    }

    protected static (Dictionary<string, string> Interface, Dictionary<string, string> Peer) ReadSections(string text, bool strict)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var peer = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? section = null;
        var hasInterface = false;
        var hasPeer = false;
        foreach (var raw in text.TrimStart('\uFEFF').Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Split('#', 2)[0].Trim();
            if (line.Length == 0)
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();
                if (name.Equals("Interface", StringComparison.OrdinalIgnoreCase))
                {
                    if (strict && hasInterface)
                        throw InvalidSections();
                    hasInterface = true;
                    section = settings;
                }
                else if (name.Equals("Peer", StringComparison.OrdinalIgnoreCase))
                {
                    if (strict && hasPeer)
                        throw InvalidSections();
                    hasPeer = true;
                    section = peer;
                }
                else
                {
                    if (strict)
                        throw InvalidSections();
                    section = null;
                }
                continue;
            }
            var separator = line.IndexOf('=');
            if (section is null || separator <= 0)
            {
                if (strict)
                    throw InvalidSections();
                continue;
            }
            var key = line[..separator].Trim();
            if (strict && section.ContainsKey(key))
                throw new FormatException(L.T("The WireGuard config contains a duplicate setting."));
            section[key] = line[(separator + 1)..].Trim();
        }
        if (strict && (!hasInterface || !hasPeer))
            throw InvalidSections();
        return (settings, peer);

        static FormatException InvalidSections() =>
            new(L.T("The WireGuard config must contain one Interface and one Peer section."));
    }

    protected static T ParseFields<T>(Dictionary<string, string> settings, Dictionary<string, string> peer,
        int? defaultPort, int defaultKeepalive) where T : WireGuardProfile, new()
    {
        var privateKey = Required(settings, "PrivateKey");
        var publicKey = Required(peer, "PublicKey");
        ValidateKey(privateKey, "PrivateKey");
        ValidateKey(publicKey, "PublicKey");
        var preshared = peer.GetValueOrDefault("PresharedKey");
        if (!string.IsNullOrEmpty(preshared))
            ValidateKey(preshared, "PresharedKey");
        var addresses = ParsePrefixes(Required(settings, "Address"), "Address");
        var allowedIPs = ParsePrefixes(peer.GetValueOrDefault("AllowedIPs") ?? "0.0.0.0/0, ::/0", "AllowedIPs");
        var mtu = ReadInt(settings, "MTU", 1280, 576, 65535);
        var keepalive = ReadInt(peer, "PersistentKeepalive", defaultKeepalive, 0, 65535);
        int[]? reserved = null;
        if (peer.GetValueOrDefault("Reserved") is { Length: > 0 } reservedValue)
        {
            reserved = SplitList(reservedValue).Select(value =>
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1).ToArray();
            if (reserved.Length != 3 || reserved.Any(value => value is < 0 or > 255))
                throw InvalidField("Reserved");
        }
        return new T
        {
            PrivateKey = privateKey, Addresses = addresses, PeerPublicKey = publicKey,
            PresharedKey = string.IsNullOrEmpty(preshared) ? null : preshared,
            Endpoint = ParseEndpoint(Required(peer, "Endpoint"), defaultPort),
            AllowedIPs = allowedIPs, Mtu = mtu, Keepalive = keepalive, Reserved = reserved
        };
    }

    protected static string Required(Dictionary<string, string> fields, string key) =>
        fields.GetValueOrDefault(key) is { Length: > 0 } value ? value
            : throw new FormatException(L.F("The WireGuard config is missing {0}.", L.Ltr(key)));

    protected static string[] SplitList(string value) =>
        value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    protected static FormatException InvalidField(string key) =>
        new(L.F("The WireGuard config contains an invalid {0}.", L.Ltr(key)));

    private static void ValidateKey(string value, string name)
    {
        Span<byte> decoded = stackalloc byte[32];
        if (!Convert.TryFromBase64String(value, decoded, out var count) || count != decoded.Length)
            throw InvalidField(name);
    }

    private static string[] ParsePrefixes(string value, string key)
    {
        var prefixes = SplitList(value);
        if (prefixes.Length == 0)
            throw InvalidField(key);
        for (var index = 0; index < prefixes.Length; index++)
        {
            var fields = prefixes[index].Split('/', 2, StringSplitOptions.TrimEntries);
            if (!IPAddress.TryParse(fields[0], out var address))
                throw InvalidField(key);
            var prefix = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
            if (fields.Length > 1 && (!int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture,
                out prefix) || prefix < 0 || prefix > (address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128)))
                throw InvalidField(key);
            prefixes[index] = FormattableString.Invariant($"{address}/{prefix}");
        }
        return prefixes;
    }

    private static int ReadInt(Dictionary<string, string> fields, string field, int fallback, int minimum, int maximum)
    {
        if (fields.GetValueOrDefault(field) is not { Length: > 0 } value)
            return fallback;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result)
            || result < minimum || result > maximum)
            throw InvalidField(field);
        return result;
    }

    private static string ParseEndpoint(string value, int? defaultPort)
    {
        string host;
        string? port = null;
        if (value.StartsWith('['))
        {
            var end = value.IndexOf(']');
            if (end < 0 || end < value.Length - 1 && value[end + 1] != ':')
                throw InvalidField("Endpoint");
            host = value[1..end];
            if (end < value.Length - 1)
                port = value[(end + 2)..];
            if (!IPAddress.TryParse(host, out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6)
                throw InvalidField("Endpoint");
        }
        else
        {
            var separator = value.IndexOf(':');
            host = separator < 0 ? value : value[..separator].Trim();
            if (separator >= 0)
                port = value[(separator + 1)..];
        }
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw InvalidField("Endpoint");
        var number = defaultPort ?? 0;
        if ((port is not null && !int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out number))
            || number is < 1 or > 65535)
            throw InvalidField("Endpoint");
        if (host.Contains(':'))
            host = $"[{host}]";
        return FormattableString.Invariant($"{host}:{number}");
    }
}
