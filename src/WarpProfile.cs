using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LinkTunnel;

internal sealed record WarpProfile
{
    public static readonly string[] GeminiDomains =
    [
        "gemini.google.com", "generativelanguage.googleapis.com", "aistudio.google.com",
        "makersuite.google.com", "bard.google.com", "ai.google.dev", "notebooklm.google.com"
    ];

    public static readonly string[] AiDomains =
    [
        .. GeminiDomains, "openai.com", "chatgpt.com", "oaistatic.com", "oaiusercontent.com",
        "claude.ai", "anthropic.com", "perplexity.ai", "x.ai", "grok.com", "deepseek.com",
        "mistral.ai", "copilot.microsoft.com", "openrouter.ai", "huggingface.co", "poe.com",
        "you.com", "ideogram.ai", "midjourney.com", "runwayml.com", "elevenlabs.io",
        "cursor.com", "cursor.sh", "labs.google"
    ];

    public static readonly string[] SpotifyDomains =
    [
        "spotify.com", "scdn.co", "spotifycdn.com", "spotify.link"
    ];

    public static readonly string[] SpotifyProcesses = ["Spotify.exe", "SpotifyWebHelper.exe"];

    public static readonly string[] CloudflareEndpoints =
    [
        "162.159.195.1:2408",
        "162.159.192.1:2408",
        "162.159.193.1:2408",
        "162.159.195.1:4500",
        "162.159.192.1:1701",
        "[2606:4700:d0::a29f:c001]:2408"
    ];

    public string PrivateKey { get; init; } = "";
    public string[] Addresses { get; init; } = [];
    public string PeerPublicKey { get; init; } = "";
    public string Endpoint { get; init; } = "";
    public string[] AllowedIPs { get; init; } = ["0.0.0.0/0", "::/0"];
    public int Mtu { get; init; } = 1280;
    public int Keepalive { get; init; } = 25;
    public int[]? Reserved { get; init; }
    public string[]? CustomDomains { get; init; }

    public string[] GetRoutedDomains() =>
        AiDomains.Concat(SpotifyDomains)
            .Concat(CustomDomains ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static bool IsBuiltInEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return true;
        var trimmed = endpoint.Trim();
        if (trimmed.StartsWith("engage.cloudflareclient.com:", StringComparison.OrdinalIgnoreCase))
            return true;
        if (CloudflareEndpoints.Any(item => item.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
            return true;
        return trimmed.StartsWith("162.159.192.", StringComparison.Ordinal)
            || trimmed.StartsWith("162.159.193.", StringComparison.Ordinal)
            || trimmed.StartsWith("162.159.195.", StringComparison.Ordinal);
    }

    public static string[] GetRotationOrder(string currentEndpoint)
    {
        var index = Array.FindIndex(CloudflareEndpoints,
            item => item.Equals(currentEndpoint, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return CloudflareEndpoints;
        return CloudflareEndpoints.Skip(index + 1).Concat(CloudflareEndpoints.Take(index + 1)).ToArray();
    }

    public static string[] ParseDomains(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in text.Split([',', ';', '\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var entry = raw.Trim();
            if (entry.Contains("://", StringComparison.Ordinal))
            {
                if (Uri.TryCreate(entry, UriKind.Absolute, out var uri))
                    entry = uri.Host;
            }
            else
            {
                var slash = entry.IndexOf('/');
                if (slash >= 0)
                    entry = entry[..slash];
            }
            entry = entry.TrimStart('*', '.').TrimEnd('.');
            if (entry.Length == 0 || !entry.Contains('.') || Uri.CheckHostName(entry) != UriHostNameType.Dns)
                continue;
            if (seen.Add(entry))
                list.Add(entry.ToLowerInvariant());
        }
        return list.ToArray();
    }

    public static WarpProfile Parse(string text)
    {
        var interfaceFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var peerFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var section = "";
        foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                continue;
            }
            var separator = line.IndexOf('=');
            if (separator <= 0)
                continue;
            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (section.Equals("Interface", StringComparison.OrdinalIgnoreCase))
                interfaceFields[key] = value;
            else if (section.Equals("Peer", StringComparison.OrdinalIgnoreCase))
                peerFields[key] = value;
        }

        string Required(Dictionary<string, string> fields, string key)
        {
            if (!fields.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
                throw new FormatException(L.F("The WARP profile is missing {0}.", L.Ltr(key)));
            return value.Trim();
        }

        var privateKey = Required(interfaceFields, "PrivateKey");
        var peerPublicKey = Required(peerFields, "PublicKey");
        ValidateKey(privateKey, "PrivateKey");
        ValidateKey(peerPublicKey, "PublicKey");
        var addresses = SplitList(Required(interfaceFields, "Address"));
        if (addresses.Length == 0 || addresses.Any(address => !IsPrefix(address)))
            throw new FormatException(L.T("The WARP profile contains an invalid address."));
        var allowedIPs = peerFields.TryGetValue("AllowedIPs", out var allowedValue)
            ? SplitList(allowedValue) : ["0.0.0.0/0", "::/0"];
        if (allowedIPs.Length == 0 || allowedIPs.Any(address => !IsPrefix(address)))
            throw new FormatException(L.T("The WARP profile contains invalid allowed IPs."));
        var endpoint = NormalizeEndpoint(Required(peerFields, "Endpoint"));
        var mtu = ReadInt(interfaceFields, "MTU", 1280);
        if (mtu is < 576 or > 65535)
            throw new FormatException(L.T("The WARP profile contains an invalid MTU."));
        var keepalive = ReadInt(peerFields, "PersistentKeepalive", 25);
        if (keepalive is < 0 or > 65535)
            throw new FormatException(L.T("The WARP profile contains an invalid keepalive value."));
        int[]? reserved = null;
        if (peerFields.TryGetValue("Reserved", out var reservedValue) && !string.IsNullOrWhiteSpace(reservedValue))
        {
            reserved = SplitList(reservedValue).Select(value =>
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : -1).ToArray();
            if (reserved.Length != 3 || reserved.Any(value => value is < 0 or > 255))
                throw new FormatException(L.T("The WARP profile contains invalid reserved bytes."));
        }
        return new WarpProfile
        {
            PrivateKey = privateKey,
            Addresses = addresses,
            PeerPublicKey = peerPublicKey,
            Endpoint = endpoint,
            AllowedIPs = allowedIPs,
            Mtu = mtu,
            Keepalive = keepalive,
            Reserved = reserved
        };
    }

    public string ToWgcf()
    {
        var text = new StringBuilder();
        text.AppendLine("[Interface]");
        text.AppendLine("PrivateKey = " + PrivateKey);
        text.AppendLine("Address = " + string.Join(", ", Addresses));
        text.AppendLine("DNS = 1.1.1.1, 1.0.0.1");
        text.AppendLine("MTU = " + Mtu.ToString(CultureInfo.InvariantCulture));
        text.AppendLine("[Peer]");
        text.AppendLine("PublicKey = " + PeerPublicKey);
        text.AppendLine("AllowedIPs = " + string.Join(", ", AllowedIPs));
        text.AppendLine("Endpoint = " + Endpoint);
        text.AppendLine("PersistentKeepalive = " + Keepalive.ToString(CultureInfo.InvariantCulture));
        if (Reserved is { Length: 3 })
            text.AppendLine("Reserved = " + string.Join(", ", Reserved));
        return text.ToString();
    }

    private static int ReadInt(Dictionary<string, string> fields, string key, int fallback)
    {
        if (!fields.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            return fallback;
        if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            throw new FormatException(L.F("The WARP profile contains an invalid {0}.", L.Ltr(key)));
        return number;
    }

    private static string[] SplitList(string value) => value.Split(',',
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static void ValidateKey(string value, string name)
    {
        try
        {
            if (Convert.FromBase64String(value).Length != 32)
                throw new FormatException();
        }
        catch (FormatException)
        {
            throw new FormatException(L.F(L.T("The WARP profile contains an invalid {0}."), L.Ltr(name)));
        }
    }

    private static bool IsPrefix(string value)
    {
        var parts = value.Split('/', 2);
        if (!IPAddress.TryParse(parts[0], out var address))
            return false;
        if (parts.Length == 1)
            return true;
        return int.TryParse(parts[1], out var prefix) && prefix >= 0 && prefix <= address.AddressFamily switch
        {
            AddressFamily.InterNetwork => 32,
            AddressFamily.InterNetworkV6 => 128,
            _ => 0
        };
    }

    private static string NormalizeEndpoint(string value)
    {
        var host = "";
        var port = 2408;
        if (value.StartsWith('['))
        {
            var close = value.IndexOf(']');
            if (close < 0)
                throw new FormatException(L.T("The WARP profile contains an invalid endpoint."));
            host = value[1..close];
            var remainder = value[(close + 1)..].TrimStart(':');
            if (remainder.Length > 0 && (!int.TryParse(remainder, out port) || port is < 1 or > 65535))
                throw new FormatException(L.T("The WARP profile contains an invalid endpoint port."));
        }
        else
        {
            var separator = value.LastIndexOf(':');
            if (separator > 0)
            {
                host = value[..separator];
                if (!int.TryParse(value[(separator + 1)..], out port) || port is < 1 or > 65535)
                    throw new FormatException(L.T("The WARP profile contains an invalid endpoint port."));
            }
            else
            {
                host = value;
            }
        }
        host = host.Trim();
        if (host.Length == 0 || (Uri.CheckHostName(host) == UriHostNameType.Unknown && !IPAddress.TryParse(host, out _)))
            throw new FormatException(L.T("The WARP profile contains an invalid endpoint host."));
        return host.Contains(':') ? $"[{host}]:{port}" : $"{host}:{port}";
    }
}
