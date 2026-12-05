using System.Text;

namespace LinkTunnel;

internal sealed record SavedSubscription(Guid Id, string Name, string Url);
internal sealed record SubscriptionNode(string Link, string Name, string Endpoint)
{
    public string Identity => Subscriptions.LinkIdentity(Link);
}
internal sealed record SubscriptionFeed(SubscriptionNode[] Nodes, int Skipped);

internal static class Subscriptions
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private const int MaxNodes = 500;
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        UseCookies = false, MaxAutomaticRedirections = 5,
        AutomaticDecompression = System.Net.DecompressionMethods.All
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public static bool TryUrl(string? value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var address) && address.Scheme is ("https" or "http")
            && address.Host.Length > 0 && address.UserInfo.Length == 0 && address.Fragment.Length == 0)
        {
            uri = address;
            return true;
        }
        uri = null!;
        return false;
    }

    public static async Task<SubscriptionFeed> FetchAsync(Uri source, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source);
            request.Headers.UserAgent.ParseAdd("Hummingbird/1.4");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes)
                throw TooLarge();
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var body = new MemoryStream();
            var buffer = new byte[16384];
            int count;
            while ((count = await stream.ReadAsync(buffer, deadline.Token).ConfigureAwait(false)) > 0)
            {
                if (body.Length + count > MaxBytes)
                    throw TooLarge();
                body.Write(buffer, 0, count);
            }
            return Parse(Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException(L.T("The subscription download timed out."));
        }
    }

    internal static SubscriptionFeed Parse(string body)
    {
        body = body.Trim().TrimStart('\uFEFF').Trim();
        if (!CandidateLines(body).Any(IsShareLink))
        {
            var base64 = string.Concat(body.Where(c => !char.IsWhiteSpace(c))).Replace('-', '+').Replace('_', '/');
            try
            {
                body = Encoding.UTF8.GetString(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')));
            }
            catch (FormatException) { throw EmptyFeed(); }
        }

        var result = new List<SubscriptionNode>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var skipped = 0;
        foreach (var link in CandidateLines(body))
        {
            if (!IsShareLink(link) || link.Length > 32768 || !seen.Add(LinkIdentity(link)))
            {
                skipped++;
                continue;
            }
            try
            {
                var parsed = Profile.Parse(link, out var name);
                var endpoint = Endpoint(parsed);
                name = new string(name.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
                if (name.Length == 0)
                    name = $"{((string)parsed["type"]).ToUpperInvariant()} · {parsed["server"]}";
                result.Add(new(link, name, endpoint));
            }
            catch (Exception error) when (error is FormatException or ArgumentException) { skipped++; }
            if (result.Count > MaxNodes)
                throw TooLarge();
        }
        if (result.Count == 0)
            throw EmptyFeed();
        return new([.. result], skipped);
    }

    internal static SavedProfiles Apply(SavedProfiles saved, SavedSubscription source, SubscriptionFeed feed, Guid? activeProfile)
    {
        var owned = saved.Profiles.Where(profile => profile.SubscriptionId == source.Id).ToArray();
        var elsewhere = saved.Profiles.Where(profile => profile.SubscriptionId != source.Id).ToArray();
        var linkKeys = elsewhere.Select(profile => LinkIdentity(profile.Link)).ToHashSet(StringComparer.Ordinal);
        var claimed = new HashSet<Guid>();
        var refreshed = new List<SavedProfile>();
        var names = elsewhere.Select(profile => profile.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matchesByLink = owned.ToLookup(profile => LinkIdentity(profile.Link), StringComparer.Ordinal);
        var exactIds = feed.Nodes.SelectMany(node => matchesByLink[node.Identity]).Select(profile => profile.Id).ToHashSet();
        var fallbackCounts = feed.Nodes.ToLookup(node => (node.Name.ToUpperInvariant(), node.Endpoint));
        var priorNodes = owned.Where(profile => !exactIds.Contains(profile.Id)).ToLookup(profile => Identity(profile.Link));

        foreach (var node in feed.Nodes)
        {
            if (!linkKeys.Add(node.Identity))
                continue;
            var existing = matchesByLink[node.Identity].FirstOrDefault(profile => !claimed.Contains(profile.Id));
            var fallbackKey = Identity(node.Link);
            if (existing is null && fallbackKey.Item1.Length > 0
                && fallbackCounts[(node.Name.ToUpperInvariant(), node.Endpoint)].Count() == 1)
            {
                var candidates = priorNodes[fallbackKey].Where(profile => !claimed.Contains(profile.Id)).Take(2).ToArray();
                if (candidates.Length == 1)
                    existing = candidates[0];
            }
            var name = existing?.Name ?? node.Name;
            if (!names.Add(name))
            {
                var baseName = name;
                for (var number = 2; !names.Add(name = $"{baseName} ({number})"); number++) { }
            }
            if (existing is not null)
            {
                claimed.Add(existing.Id);
                refreshed.Add(existing with
                {
                    Name = name, Link = node.Link,
                    LowLatency = existing.LowLatency && XrayBridge.SupportsAcceleration(Profile.Parse(node.Link))
                });
            }
            else
            {
                refreshed.Add(new(Guid.NewGuid(), name, node.Link, SubscriptionId: source.Id));
            }
        }
        if (activeProfile is { } active && owned.FirstOrDefault(profile => profile.Id == active) is { } connected
            && !claimed.Contains(active))
            refreshed.Add(connected);

        var sources = saved.Subscriptions ?? [];
        var profiles = elsewhere.Concat(refreshed).ToArray();
        return saved with
        {
            Profiles = profiles,
            SelectedId = profiles.Any(profile => profile.Id == saved.SelectedId) ? saved.SelectedId : profiles.FirstOrDefault()?.Id,
            Subscriptions = sources.Any(item => item.Id == source.Id) ? sources : [.. sources, source]
        };
    }

    internal static string LinkIdentity(string link) => Profile.NormalizeInput(link).Split('#', 2)[0];

    private static IEnumerable<string> CandidateLines(string body) =>
        body.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => Profile.NormalizeInput(line.TrimStart('\uFEFF')))
            .Where(line => line.Length > 0 && !line.StartsWith('#'));

    private static bool IsShareLink(string value) => value.StartsWith("vless://", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase);

    private static string Endpoint(Dictionary<string, object> profile) =>
        $"{profile["type"]}|{((string)profile["server"]).ToLowerInvariant()}|{profile["server_port"]}";

    private static (string Name, string Endpoint) Identity(string link)
    {
        try
        {
            var parsed = Profile.Parse(link, out var name);
            return (new string(name.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim().ToUpperInvariant(), Endpoint(parsed));
        }
        catch (Exception error) when (error is FormatException or ArgumentException) { return ("", ""); }
    }

    private static FormatException EmptyFeed() => new(L.T("The subscription contains no usable VLESS or VMess links."));
    private static FormatException TooLarge() => new(L.T("The subscription exceeds the size or profile limit."));
}
