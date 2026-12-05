using System.Text.Json;

namespace LinkTunnel.Tests;

public sealed class GeminiRoutingTests
{
    private static readonly Dictionary<string, object> Profile = new()
    {
        ["type"] = "vless",
        ["tag"] = "tunnel",
        ["server"] = "192.0.2.1",
        ["server_port"] = 443,
        ["uuid"] = "00000000-0000-0000-0000-000000000000"
    };

    [Fact]
    public void WarpRoutesGeminiDependenciesThroughWarp()
    {
        var warp = ValidWarp();

        var config = BuildConfig(warp: warp);

        AssertDomainsStayTogether(config, "warp");
    }

    [Fact]
    public void ProtonRoutesGeminiDependenciesThroughProton()
    {
        var proton = ValidProton();

        var config = BuildConfig(proton: proton);

        AssertDomainsStayTogether(config, "proton");
    }

    private static void AssertDomainsStayTogether(string config, string outbound)
    {
        using var json = JsonDocument.Parse(config);
        var routeRules = json.RootElement.GetProperty("route").GetProperty("rules").EnumerateArray();
        var domainRules = routeRules
            .Where(rule => rule.TryGetProperty("outbound", out var target) &&
                target.GetString() == outbound &&
                rule.TryGetProperty("domain_suffix", out _))
            .ToArray();

        Assert.NotEmpty(domainRules);
        var domains = domainRules
            .SelectMany(rule => rule.GetProperty("domain_suffix").EnumerateArray().Select(item => item.GetString()!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var required in new[] { "gemini.google.com", "google.com", "googleapis.com",
                     "googleusercontent.com", "gstatic.com", "challenges.cloudflare.com",
                     "antigravity.google", "antigravity.google.com", "flow.google.com" })
        {
            Assert.Contains(required, domains);
        }
    }

    private static string BuildConfig(WarpProfile? warp = null, ProtonProfile? proton = null) =>
        Tunnel.MakeConfig(Profile, SplitMode.All, [], 1080, "test-password", warp: warp,
            warpProbePort: 1081, baseProbePort: 1082, proton: proton);

    private static WarpProfile ValidWarp() => new()
    {
        PrivateKey = "AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE=",
        PeerPublicKey = "AgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgI=",
        Endpoint = "162.159.192.1:2408",
        Addresses = ["10.0.0.2/32"],
        AllowedIPs = ["0.0.0.0/0", "::/0"]
    };

    private static ProtonProfile ValidProton() => new()
    {
        PrivateKey = "AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE=",
        PeerPublicKey = "AgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgI=",
        Endpoint = "192.0.2.2:51820",
        Addresses = ["10.0.0.3/32"],
        AllowedIPs = ["0.0.0.0/0"],
        DnsServer = "10.0.0.1"
    };
}
