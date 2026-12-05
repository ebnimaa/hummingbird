using System.Globalization;
using System.Text;

namespace LinkTunnel;

internal sealed record WarpProfile : WireGuardProfile
{
    public static readonly string[] GeminiDomains =
    [
        "gemini.google.com", "generativelanguage.googleapis.com", "aistudio.google.com",
        "makersuite.google.com", "bard.google.com", "ai.google.dev", "notebooklm.google.com"
    ];

    public static readonly string[] AiDomains =
    [
        .. GeminiDomains, "antigravity.google", "antigravity.google.com", "flow.google.com",
        "openai.com", "chatgpt.com", "oaistatic.com", "oaiusercontent.com",
        "claude.ai", "anthropic.com", "perplexity.ai", "x.ai", "grok.com", "deepseek.com",
        "mistral.ai", "copilot.microsoft.com", "openrouter.ai", "huggingface.co", "poe.com",
        "you.com", "ideogram.ai", "midjourney.com", "runwayml.com", "elevenlabs.io",
        "cursor.com", "cursor.sh", "labs.google"
    ];

    public static readonly string[] SecondHopSupportDomains =
    [
        "google.com", "googleapis.com", "googleusercontent.com", "gstatic.com", "googlehosted.com",
        "cloudflare.com", "challenges.cloudflare.com", "cloudflareinsights.com", "cf-assets.com"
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

    public string[]? CustomDomains { get; init; }

    public string[] GetRoutedDomains() =>
        AiDomains.Concat(SecondHopSupportDomains).Concat(SpotifyDomains)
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
        var (settings, peer) = ReadSections(text, strict: false);
        return ParseFields<WarpProfile>(settings, peer, defaultPort: 2408, defaultKeepalive: 25);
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
        if (PresharedKey is { Length: > 0 })
            text.AppendLine("PresharedKey = " + PresharedKey);
        text.AppendLine("AllowedIPs = " + string.Join(", ", AllowedIPs));
        text.AppendLine("Endpoint = " + Endpoint);
        text.AppendLine("PersistentKeepalive = " + Keepalive.ToString(CultureInfo.InvariantCulture));
        if (Reserved is { Length: 3 })
            text.AppendLine("Reserved = " + string.Join(", ", Reserved));
        return text.ToString();
    }
}
