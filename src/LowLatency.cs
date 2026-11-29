using System.Text.Json;

namespace LinkTunnel;

internal sealed record LowLatency(int XrayPort, int EgressPort)
{
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "engine", "xray", "xray.exe");

    public static bool Supports(Dictionary<string, object> profile) =>
        (string)profile["type"] == "vless" && !profile.ContainsKey("transport") &&
        !profile.ContainsKey("flow") && profile.GetValueOrDefault("tls") is Dictionary<string, object> tls &&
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
            ["publicKey"] = reality["public_key"],
            ["shortId"] = reality["short_id"],
            ["spiderX"] = string.IsNullOrWhiteSpace(spiderX) ? "/" : spiderX
        };
        return JsonSerializer.Serialize(new
        {
            log = new { loglevel = "warning" },
            inbounds = new[] { new { tag = "mux-in", protocol = "socks", listen = "127.0.0.1", port = XrayPort,
                settings = new { auth = "password", accounts = new[] { new { user = "mux", pass = password } } } } },
            outbounds = new object[]
            {
                new { protocol = "vless", tag = "proxy",
                    settings = new { vnext = new[] { new { address = profile["server"], port = profile["server_port"],
                        users = new[] { new { id = profile["uuid"], encryption = "none" } } } } },
                    streamSettings = new { network = "raw", security = "reality", realitySettings,
                        sockopt = new { dialerProxy = "egress" } },
                    mux = new { enabled = true, concurrency = 8 } },
                new { protocol = "socks", tag = "egress",
                    settings = new { servers = new[] { new { address = "127.0.0.1", port = EgressPort,
                        users = new[] { new { user = "egress", pass = password } } } } } }
            }
        });
    }
}
