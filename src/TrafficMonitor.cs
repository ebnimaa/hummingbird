using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinkTunnel;

internal readonly record struct TrafficRate(double Download, double Upload);
internal readonly record struct TrafficCounters(long DownloadBytes, long UploadBytes, long Timestamp);
internal sealed record TrafficEndpoint(int Port, string Secret);

internal sealed class CoreTrafficReader : IDisposable
{
    private readonly HttpClient client;
    private readonly bool subtractRelay;
    private readonly Dictionary<Guid, (long Download, long Upload)> relayConnections = [];
    private long relayDownload;
    private long relayUpload;
    private GeminiConnection? observedGeminiConnection;
    private DateTimeOffset observedGeminiStart;

    public GeminiConnection? ObservedGeminiConnection => Volatile.Read(ref observedGeminiConnection);

    public CoreTrafficReader(TrafficEndpoint endpoint, bool subtractRelay)
    {
        this.subtractRelay = subtractRelay;
        client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{endpoint.Port}/"),
            Timeout = TimeSpan.FromMilliseconds(900)
        };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Secret);
    }

    public async Task<TrafficCounters?> ReadAsync()
    {
        try
        {
            var snapshot = await client.GetFromJsonAsync<Snapshot>("connections").ConfigureAwait(false);
            if (snapshot is null)
                return null;
            var connections = snapshot.Connections ?? [];
            var (gemini, start) = NewestGeminiConnection(connections);
            if (gemini is not null && start >= observedGeminiStart)
            {
                observedGeminiStart = start;
                Volatile.Write(ref observedGeminiConnection, gemini);
            }
            if (subtractRelay)
                SubtractRelayTraffic(connections);
            return new TrafficCounters(Math.Max(0, snapshot.Download - relayDownload),
                Math.Max(0, snapshot.Upload - relayUpload), Stopwatch.GetTimestamp());
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or ObjectDisposedException)
        {
            return null;
        }
    }

    private static (GeminiConnection? Connection, DateTimeOffset Start) NewestGeminiConnection(Connection[] connections)
    {
        var match = connections
            .Where(item => item.Metadata is { Type: "tun/system", Host: { } host }
                && WarpProfile.GeminiDomains.Contains(host.TrimEnd('.'), StringComparer.OrdinalIgnoreCase)
                && item.Chains is { Length: > 0 } chains
                && chains[^1] is ("tunnel" or "warp" or "proton" or "direct" or "accelerated"))
            .MaxBy(item => item.Start);
        if (match?.Metadata is not { Host: { } hostname } metadata)
            return default;
        var outbound = match.Chains![^1];
        var ipVersion = IPAddress.TryParse(metadata.DestinationIp, out var address)
            ? address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 4 : 6
            : (int?)null;
        return (new(hostname, outbound, ipVersion), match.Start);
    }

    private void SubtractRelayTraffic(Connection[] connections)
    {
        var active = new HashSet<Guid>();
        foreach (var connection in connections)
        {
            if (connection.Metadata?.Type != "socks/mux-egress" || !active.Add(connection.Id))
                continue;
            // Mux uses long-lived relay sockets. Accumulate their observed deltas
            // so closing a socket doesn't add its traffic back into the chart.
            var previous = relayConnections.GetValueOrDefault(connection.Id);
            relayDownload += Math.Max(0, connection.Download - previous.Download);
            relayUpload += Math.Max(0, connection.Upload - previous.Upload);
            relayConnections[connection.Id] = (connection.Download, connection.Upload);
        }
        foreach (var id in relayConnections.Keys.Where(id => !active.Contains(id)).ToArray())
            relayConnections.Remove(id);
    }

    public void Dispose() => client.Dispose();

    private sealed record Snapshot(
        [property: JsonPropertyName("downloadTotal")] long Download,
        [property: JsonPropertyName("uploadTotal")] long Upload,
        Connection[]? Connections);
    private sealed record Connection(Guid Id, long Download, long Upload, ConnectionMetadata? Metadata,
        DateTimeOffset Start, string[]? Chains);
    private sealed record ConnectionMetadata(string Type, string? Host,
        [property: JsonPropertyName("destinationIP")] string? DestinationIp);
}

internal sealed class TrafficMonitor
{
    private TrafficCounters? previous;

    public TrafficRate? Observe(TrafficCounters? sample)
    {
        var before = previous;
        previous = sample;
        if (before is not { } old || sample is not { } now)
            return null;
        var seconds = (now.Timestamp - old.Timestamp) / (double)Stopwatch.Frequency;
        if (seconds <= 0)
            return null;
        return new TrafficRate(Math.Max(0, now.DownloadBytes - old.DownloadBytes) / seconds,
            Math.Max(0, now.UploadBytes - old.UploadBytes) / seconds);
    }

    public void Reset() => previous = null;
}
