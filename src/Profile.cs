using System.Globalization;
using System.Net;
using System.Text.Json;

namespace LinkTunnel;

internal static class Profile
{
    public static Dictionary<string, object> Parse(string input) => Parse(input, out _);

    public static Dictionary<string, object> Parse(string input, out string suggestedName)
    {
        input = NormalizeInput(input);
        if (input.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase))
            return ParseVmess(input[8..], out suggestedName);
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "vless")
            throw new FormatException(L.T("Paste a vless:// or vmess:// share link."));
        suggestedName = Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));

        var fields = ParseQuery(uri.Query);
        string Field(string key) => fields.GetValueOrDefault(key) ?? "";
        if (Field("encryption") is not ("" or "none"))
            throw new FormatException(L.T("This VLESS encryption option is unsupported."));

        var outbound = Base("vless", uri.IdnHost.Trim('[', ']'), uri.Port, Uri.UnescapeDataString(uri.UserInfo));
        var flow = Field("flow");
        if (flow.Equals("xtls-rprx-vision-udp443", StringComparison.OrdinalIgnoreCase))
            flow = "xtls-rprx-vision";
        if (flow is not ("" or "xtls-rprx-vision"))
            throw new FormatException(L.T("This VLESS flow is unsupported."));
        Put(outbound, "flow", flow);
        AddTransport(outbound, Field("type"), Field("host"), Field("path"), Field("serviceName"), Field("headerType"), Field("mode"));
        AddTls(outbound, Field("security"), Field("sni").Replace(@"\.", "."), Field("host"), Field("alpn"), Field("fp"),
            Field("pbk").Replace(@"\_", "_").Replace(@"\-", "-"), Field("sid"), Field("allowInsecure"));
        return outbound;
    }

    public static string ExtractSpiderX(string input)
    {
        input = NormalizeInput(input);
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "vless")
            return "/";
        var fields = ParseQuery(uri.Query);
        var spx = fields.GetValueOrDefault("spx")?.Trim() ?? "";
        return spx.Length > 0 ? spx : "/";
    }

    private static string NormalizeInput(string input)
    {
        input = input.Trim();
        // Chat and Markdown can escape the scheme colon in copied share links.
        if (input.StartsWith(":vless", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith(":vmess", StringComparison.OrdinalIgnoreCase))
            input = input[1..];
        if (input.StartsWith(@"vless\://", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith(@"vmess\://", StringComparison.OrdinalIgnoreCase))
            input = input.Remove(5, 1);
        return input;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = item.Split('=', 2);
            if (parts.Length == 2)
                fields[Uri.UnescapeDataString(parts[0])] = Uri.UnescapeDataString(parts[1]);
        }
        return fields;
    }

    private static Dictionary<string, object> ParseVmess(string payload, out string suggestedName)
    {
        try
        {
            var parts = payload.Split('#', 2);
            payload = Uri.UnescapeDataString(parts[0]).Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new FormatException(L.T("The VMess link must contain a JSON profile."));
            string Field(string key) => doc.RootElement.TryGetProperty(key, out var value)
                ? value.ToString().Trim() : "";
            suggestedName = Field("ps");
            if (suggestedName.Length == 0 && parts.Length == 2)
                suggestedName = Uri.UnescapeDataString(parts[1]);

            var outbound = Base("vmess", Field("add"), int.TryParse(Field("port"), out var port) ? port : -1, Field("id"));
            var cipher = Field("scy");
            outbound["security"] = cipher.Length > 0 ? cipher : "auto";
            var aid = Field("aid");
            if (aid.Length > 0)
            {
                if (!int.TryParse(aid, out var alterId) || alterId < 0 || alterId > 65535)
                    throw new FormatException(L.T("Invalid VMess alter ID."));
                outbound["alter_id"] = alterId;
            }
            var net = Field("net");
            var grpc = net == "grpc";
            AddTransport(outbound, net, grpc ? "" : Field("host"), Field("path"), Field("path"),
                grpc || net is "h2" or "http" ? "" : Field("type"), grpc ? Field("type") : "");
            AddTls(outbound, Field("tls"), Field("sni"), grpc ? "" : Field("host"), Field("alpn"),
                Field("fp"), "", "", Field("allowInsecure"));
            return outbound;
        }
        catch (JsonException) { throw new FormatException(L.T("Invalid VMess JSON in the share link.")); }
        catch (FormatException e) when (e.Message.Contains("Base-64", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException(L.T("Invalid VMess share link. Expected a Base64-encoded JSON profile."));
        }
    }

    private static Dictionary<string, object> Base(string type, string host, int port, string id)
    {
        host = host.Trim('[', ']');
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || port is < 1 or > 65535)
            throw new FormatException(L.T("The profile needs a valid server address and port."));
        if (!Guid.TryParse(id, out var uuid))
            throw new FormatException(L.T("The profile needs a valid UUID."));
        if (!IPAddress.TryParse(host, out _))
            host = new IdnMapping().GetAscii(host);
        return new() { ["type"] = type, ["tag"] = "tunnel", ["server"] = host,
            ["server_port"] = port, ["uuid"] = uuid.ToString("D") };
    }

    private static void AddTransport(Dictionary<string, object> outbound, string type, string host,
        string path, string service, string header, string mode)
    {
        if (header is not ("" or "none"))
            throw new FormatException(L.T("This transport header type is unsupported."));
        if (type is "" or "tcp" or "raw")
            return;
        var transport = new Dictionary<string, object>();
        transport["type"] = type switch
        {
            "ws" or "grpc" or "httpupgrade" or "quic" => type,
            "http" or "h2" => "http",
            _ => throw new FormatException(L.T("This transport is not supported yet."))
        };
        if (type == "grpc")
        {
            if (mode is not ("" or "gun" or "none"))
                throw new FormatException(L.T("This gRPC mode is unsupported."));
            Put(transport, "service_name", service);
        }
        else if (type is "http" or "h2")
        {
            Put(transport, "path", path);
            if (host.Length > 0)
                transport["host"] = host.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        }
        else if (type is "ws" or "httpupgrade")
        {
            var separator = path.LastIndexOf("?ed=", StringComparison.Ordinal);
            if (type == "ws" && separator >= 0
                && uint.TryParse(path[(separator + 4)..], out var earlyData))
            {
                path = path[..separator];
                transport["max_early_data"] = earlyData;
                transport["early_data_header_name"] = "Sec-WebSocket-Protocol";
            }
            Put(transport, "path", path);
            if (host.Length > 0)
            {
                if (type == "ws")
                    transport["headers"] = new Dictionary<string, string> { ["Host"] = host };
                else
                    transport["host"] = host;
            }
        }
        outbound["transport"] = transport;
    }

    private static void AddTls(Dictionary<string, object> outbound, string security, string sni,
        string host, string alpn, string fingerprint, string publicKey, string shortId, string insecure)
    {
        if (security is "" or "none")
            return;
        if (security is not ("tls" or "reality"))
            throw new FormatException(L.T("This TLS security mode is unsupported."));
        var tls = new Dictionary<string, object> { ["enabled"] = true };
        var name = sni.Length > 0 ? sni : host.Split(',')[0].Trim();
        Put(tls, "server_name", name);
        if (alpn.Length > 0)
            tls["alpn"] = alpn.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (insecure.Equals("1", StringComparison.OrdinalIgnoreCase)
            || insecure.Equals("true", StringComparison.OrdinalIgnoreCase))
            tls["insecure"] = true;
        if (security == "reality")
        {
            if (publicKey.Length == 0 || name.Length == 0)
                throw new FormatException(L.T("REALITY requires an SNI and a public key."));
            tls["reality"] = new Dictionary<string, object> {
                ["enabled"] = true, ["public_key"] = publicKey, ["short_id"] = shortId };
        }
        if (security == "reality" || fingerprint.Length > 0)
            tls["utls"] = new Dictionary<string, object> {
                ["enabled"] = true, ["fingerprint"] = fingerprint.Length > 0 ? fingerprint : "chrome" };
        outbound["tls"] = tls;
    }

    private static void Put(Dictionary<string, object> target, string key, string value)
    {
        if (value.Length > 0)
            target[key] = value;
    }
}
