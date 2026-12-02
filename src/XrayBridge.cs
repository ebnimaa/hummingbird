using System.Text.Json;

namespace LinkTunnel;

internal sealed record XrayBridge(int XrayPort, int EgressPort, bool FullTunnel = false)
{
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "engine", "xray", "xray.exe");

    public static bool SupportsAcceleration(Dictionary<string, object> profile) =>
        (string)profile["type"] == "vless" && !profile.ContainsKey("transport") &&
        !profile.ContainsKey("flow") && !Profile.RequiresXray(profile) &&
        profile.GetValueOrDefault("tls") is Dictionary<string, object> tls &&
        tls.ContainsKey("reality");

    public string MakeConfig(Dictionary<string, object> profile, string password, string spiderX = "/")
    {
        var tls = (Dictionary<string, object>)profile["tls"];
        var reality = (Dictionary<string, object>)tls["reality"];
        var utls = (Dictionary<string, object>)tls["utls"];
        var realitySettings = new Dictionary<string, object>
        {
            ["serverName"] = tls["server_name"],
            ["fingerprint"] = utls["fingerprint"],
            ["password"] = reality["public_key"],
            ["shortId"] = reality["short_id"],
            ["spiderX"] = string.IsNullOrWhiteSpace(spiderX) ? "/" : spiderX
        };
        if (profile.TryGetValue("xray_reality_verify", out var verifier))
            realitySettings["mldsa65Verify"] = verifier;
        var user = new Dictionary<string, object>
        {
            ["id"] = profile["uuid"],
            ["encryption"] = profile.GetValueOrDefault("xray_encryption") ?? "none"
        };
        if (profile.TryGetValue("flow", out var flow))
            user["flow"] = flow;
        return JsonSerializer.Serialize(new
        {
            log = new { loglevel = "warning" },
            inbounds = new[] { new { tag = "mux-in", protocol = "socks", listen = "127.0.0.1", port = XrayPort,
                settings = new { auth = "password", udp = FullTunnel, ip = "127.0.0.1",
                    accounts = new[] { new { user = "mux", pass = password } } } } },
            outbounds = new object[]
            {
                new { protocol = "vless", tag = "proxy",
                    settings = new { vnext = new[] { new { address = profile["server"], port = profile["server_port"],
                        users = new[] { user } } } },
                    streamSettings = new { network = "raw", security = "reality", realitySettings,
                        sockopt = new { dialerProxy = "egress" } },
                    mux = new { enabled = !FullTunnel, concurrency = 8 } },
                new { protocol = "socks", tag = "egress",
                    settings = new { servers = new[] { new { address = "127.0.0.1", port = EgressPort,
                        users = new[] { new { user = "egress", pass = password } } } } } }
            }
        });
    }
}
