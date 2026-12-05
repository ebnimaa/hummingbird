namespace LinkTunnel;

internal enum GeminiOutcome { Response, SignIn, Challenge, Redirect, HttpError, DnsError, TlsError, ConnectionError, Timeout, Unavailable }

internal sealed record GeminiResult(GeminiOutcome Outcome, int? HttpStatus = null, string? Redirect = null,
    int? FirstStatus = null, long? ElapsedMs = null, string? FirstRedirect = null);

internal sealed record RouteComparison(GeminiResult Base, GeminiResult SecondHop, string? BaseExitIp = null,
    string? SecondHopExitIp = null);
internal sealed record GeminiConnection(string Host, string Outbound, int? IpVersion);

internal interface IRouteDiagnostics
{
    Task<RouteComparison> CompareGeminiRoutesAsync(CancellationToken token);
    GeminiConnection? ObservedGeminiConnection { get; }
}

internal static class GeminiDiagnostics
{
    private static readonly Uri Page = new("https://gemini.google.com/");
    private static readonly GeminiResult Unavailable = new(GeminiOutcome.Unavailable);

    public static async Task<GeminiResult> ProbeAsync(HttpClient? client, CancellationToken token)
    {
        if (client is null)
            return Unavailable;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        int? firstStatus = null;
        string? firstRedirect = null;
        var uri = Page;
        try
        {
            for (var hop = 0; ; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                    .ConfigureAwait(false);
                var code = (int)response.StatusCode;
                var redirect = code is >= 300 and < 400 && response.Headers.Location is { } location
                    && Uri.TryCreate(uri, location, out var target) ? target : null;
                var outcome = Classify(code, redirect);
                // Follow one ordinary Gemini navigation. Cross-origin redirects are diagnostic evidence.
                if (hop == 0 && redirect is not null && outcome == GeminiOutcome.Redirect
                    && redirect.Scheme == Uri.UriSchemeHttps && redirect.IsDefaultPort && redirect.UserInfo.Length == 0
                    && redirect.Host.Equals(Page.Host, StringComparison.OrdinalIgnoreCase))
                {
                    firstStatus = code;
                    firstRedirect = DescribeRedirect(redirect);
                    uri = redirect;
                    continue;
                }
                return new(outcome, code, DescribeRedirect(redirect), firstStatus, timer.ElapsedMilliseconds, firstRedirect);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(GeminiOutcome.Timeout, FirstStatus: firstStatus, ElapsedMs: timer.ElapsedMilliseconds,
                FirstRedirect: firstRedirect);
        }
        catch (ObjectDisposedException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        catch (HttpRequestException error)
        {
            token.ThrowIfCancellationRequested();
            var outcome = error.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => GeminiOutcome.DnsError,
                HttpRequestError.SecureConnectionError => GeminiOutcome.TlsError,
                _ => GeminiOutcome.ConnectionError
            };
            return new(outcome, FirstStatus: firstStatus, ElapsedMs: timer.ElapsedMilliseconds, FirstRedirect: firstRedirect);
        }
    }

    internal static GeminiOutcome Classify(int code, Uri? redirect)
    {
        if (code is >= 200 and < 300)
            return GeminiOutcome.Response;
        if (code is < 300 or >= 400)
            return GeminiOutcome.HttpError;
        if (redirect is not { IsAbsoluteUri: true } || redirect.Scheme != Uri.UriSchemeHttps)
            return GeminiOutcome.Redirect;
        if ((redirect.Host.Equals("google.com", StringComparison.OrdinalIgnoreCase)
            || redirect.Host.EndsWith(".google.com", StringComparison.OrdinalIgnoreCase))
            && (redirect.AbsolutePath.Equals("/sorry", StringComparison.OrdinalIgnoreCase)
            || redirect.AbsolutePath.StartsWith("/sorry/", StringComparison.OrdinalIgnoreCase)))
            return GeminiOutcome.Challenge;
        return redirect.Host.Equals("accounts.google.com", StringComparison.OrdinalIgnoreCase)
            ? GeminiOutcome.SignIn : GeminiOutcome.Redirect;
    }

    private static string? DescribeRedirect(Uri? redirect)
    {
        if (redirect is not { IsAbsoluteUri: true } || redirect.Scheme != Uri.UriSchemeHttps)
            return null;
        // Emit the redirect host and recognized public paths only. URLs can contain account identifiers.
        var path = redirect.AbsolutePath;
        if (path.Equals("/sorry", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/sorry/", StringComparison.OrdinalIgnoreCase))
            return redirect.IdnHost + "/sorry/";
        return path.Equals("/app", StringComparison.OrdinalIgnoreCase) ? redirect.IdnHost + "/app" : redirect.IdnHost;
    }
}
