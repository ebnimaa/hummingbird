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
        var encryption = UnescapeKey(Field("encryption"));
        var verifier = UnescapeKey(Field("pqv"));
        if (encryption is not ("" or "none") && !IsXrayEncryption(encryption))
            throw new FormatException(L.T("This VLESS encryption option is unsupported."));
        var requiresXray = encryption is not ("" or "none") || verifier.Length > 0;
        if (requiresXray && (Field("security") != "reality" || Field("type") is not ("" or "tcp" or "raw")))
            throw new FormatException(L.T("This VLESS encryption requires a TCP REALITY profile."));
        if (verifier.Length > 0 && !HasKeySize(verifier, 1952))
            throw new FormatException(L.T("The REALITY post-quantum verification key is invalid."));

        var outbound = Base("vless", uri.IdnHost.Trim('[', ']'), uri.Port, Uri.UnescapeDataString(uri.UserInfo));
        var flow = Field("flow");
        if (flow.Equals("xtls-rprx-vision-udp443", StringComparison.OrdinalIgnoreCase))
            flow = requiresXray ? "xtls-rprx-vision-udp443" : "xtls-rprx-vision";
        if (flow is not ("" or "xtls-rprx-vision" or "xtls-rprx-vision-udp443"))
            throw new FormatException(L.T("This VLESS flow is unsupported."));
        Put(outbound, "flow", flow);
        AddTransport(outbound, Field("type"), Field("host"), Field("path"), Field("serviceName"), Field("headerType"), Field("mode"));
        AddTls(outbound, Field("security"), Field("sni").Replace(@"\.", "."), Field("host"), Field("alpn"), Field("fp"),
            UnescapeKey(Field("pbk")), Field("sid"), Field("allowInsecure"));
        if (requiresXray)
        {
            outbound["xray_encryption"] = encryption.Length > 0 ? encryption : "none";
            Put(outbound, "xray_reality_verify", verifier);
        }
        return outbound;
    }

    public static bool RequiresXray(Dictionary<string, object> profile) => profile.ContainsKey("xray_encryption");

    private static string UnescapeKey(string value) => value.Replace(@"\_", "_").Replace(@"\-", "-");

    private static bool IsXrayEncryption(string value)
    {
        var parts = value.Split('.');
        if (parts.Length < 4 || parts[0] != "mlkem768x25519plus"
            || parts[1] is not ("native" or "xorpub" or "random") || parts[2] is not ("0rtt" or "1rtt"))
            return false;
        var keys = parts.Skip(3).SkipWhile(part => part.Length < 20 && part.Length > 0
            && part.All(c => char.IsAsciiDigit(c) || c == '-')).ToArray();
        return keys.Length > 0 && keys.All(key => HasKeySize(key, 32, 1184));
    }

    private static bool HasKeySize(string value, params int[] sizes)
    {
        if (value.Length > 4096 || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
            return false;
        var standard = value.Replace('-', '+').Replace('_', '/');
        standard = standard.PadRight((standard.Length + 3) / 4 * 4, '=');
        Span<byte> decoded = stackalloc byte[3072];
        return Convert.TryFromBase64String(standard, decoded, out var length) && sizes.Contains(length);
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

    internal static string NormalizeInput(string input)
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
        var parts = payload.Split('#', 2);
        payload = Uri.UnescapeDataString(parts[0]).Replace('-', '+').Replace('_', '/');
        payload = string.Concat(payload.Where(character => !char.IsWhiteSpace(character)));
        payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
        byte[] json;
        try { json = Convert.FromBase64String(payload); }
        catch (FormatException)
        {
            throw new FormatException(L.T("Invalid VMess share link. Expected a Base64-encoded JSON profile."));
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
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
    }

    private static Dictionary<string, object> Base(string type, string host, int port, string id)
    {
        host = host.Trim('[', ']');
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || port is < 1 or > 65535)
            throw new FormatException(L.T("The profile needs a valid server address and port."));
        if (!Guid.TryParse(id, out var uuid))
            throw new FormatException(L.T("The profile needs a valid UUID."));
        if (!IPAddress.TryParse(host, out _))
        {
            try { host = new IdnMapping().GetAscii(host); }
            catch (ArgumentException)
            {
                throw new FormatException(L.T("The profile needs a valid server address and port."));
            }
        }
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
