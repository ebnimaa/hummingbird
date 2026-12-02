namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private readonly Button diagnosticsTabButton = new() { Text = L.T("Diagnostics") };
    private readonly Panel diagnosticsPage = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Button compareRoutes = new() { Text = L.T("Compare routes") };
    private readonly CheckBox geminiIpv6Only = new() { Text = L.T("Gemini over WARP uses IPv6 only"), AutoSize = true };
    private readonly Label routeStatus = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label baseResult = DashboardTheme.Label("—", 20, strong: true);
    private readonly Label warpResult = DashboardTheme.Label("—", 20, strong: true);
    private readonly Label baseDetail = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label warpResultDetail = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label browserResult = DashboardTheme.Label("", 10);
    private CancellationTokenSource? comparison;
    private bool comparisonStarted;

    private void RefreshDiagnostics(bool ready, bool hasProfile)
    {
        geminiIpv6Only.Enabled = ready && hasProfile;
        var running = comparison is not null;
        compareRoutes.Enabled = running ? !comparison!.IsCancellationRequested : ready && tunnel is IRouteDiagnostics;
        compareRoutes.Text = L.T(running ? "Cancel" : "Compare routes");
        if (!comparisonStarted)
            routeStatus.Text = L.T(tunnel is IRouteDiagnostics ? "Ready to compare Gemini routes." : "Connect a profile to compare routes.");
        if (tunnel is IRouteDiagnostics { ObservedGeminiConnection: { } observed })
        {
            var route = L.T(observed.Outbound switch
            {
                "warp" => "Cloudflare WARP",
                "accelerated" => "Low latency",
                "direct" => "Direct / bypass",
                _ => "Base tunnel"
            });
            browserResult.Text = observed.IpVersion is { } version
                ? L.F("{0} via {1} · IPv{2}", L.Ltr(observed.Host), route, L.Number(version))
                : L.F("{0} via {1}", L.Ltr(observed.Host), route);
        }
        else
        {
            browserResult.Text = L.T("No Gemini connection observed in this session.");
        }
    }

    private async Task ToggleRouteComparisonAsync()
    {
        if (comparison is { } current)
        {
            current.Cancel();
            RefreshControls();
            return;
        }
        if (tunnel is not IRouteDiagnostics active || busy || exitRequested || warpOperation is not null)
            return;

        using var token = new CancellationTokenSource();
        comparison = token;
        comparisonStarted = true;
        ResetRouteResults();
        routeStatus.Text = L.T("Comparing routes…");
        RefreshControls();
        try
        {
            var result = await active.CompareGeminiRoutesAsync(token.Token);
            token.Token.ThrowIfCancellationRequested();
            if (IsDisposed || !ReferenceEquals(active, tunnel))
                return;
            ShowRouteResult(result.Base, baseResult, baseDetail);
            ShowRouteResult(result.Warp, warpResult, warpResultDetail);
            routeStatus.Text = L.T("Comparison complete");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (!IsDisposed && ReferenceEquals(active, tunnel))
                routeStatus.Text = L.T("Comparison cancelled");
        }
        finally
        {
            if (ReferenceEquals(comparison, token))
                comparison = null;
            if (!IsDisposed)
                RefreshControls();
        }
    }

    private void ResetRouteResults()
    {
        baseResult.Text = warpResult.Text = "—";
        baseResult.ForeColor = warpResult.ForeColor = DashboardTheme.Ink;
        baseDetail.Text = warpResultDetail.Text = "";
    }

    private void ClearRouteComparison()
    {
        comparison?.Cancel();
        comparison = null;
        comparisonStarted = false;
        ResetRouteResults();
    }

    private static void ShowRouteResult(GeminiResult result, Label heading, Label detail)
    {
        heading.Text = result.HttpStatus is { } status ? L.F("HTTP {0}", L.Number(status)) : "—";
        heading.ForeColor = result.Outcome switch
        {
            GeminiOutcome.Response => DashboardTheme.Active,
            GeminiOutcome.Challenge or GeminiOutcome.HttpError or GeminiOutcome.DnsError or GeminiOutcome.TlsError
                or GeminiOutcome.ConnectionError or GeminiOutcome.Timeout => DashboardTheme.Warning,
            _ => DashboardTheme.Ink
        };
        var message = L.T(result.Outcome switch
        {
            GeminiOutcome.Response => "Page responded",
            GeminiOutcome.SignIn => "Google sign-in redirect",
            GeminiOutcome.Challenge => "Google unusual traffic challenge",
            GeminiOutcome.Redirect => "Redirect received",
            GeminiOutcome.HttpError => "HTTP error response",
            GeminiOutcome.DnsError => "DNS lookup failed",
            GeminiOutcome.TlsError => "TLS connection failed",
            GeminiOutcome.ConnectionError => "Tunnel or connection failed",
            GeminiOutcome.Timeout => "Request timed out",
            _ => "Enable WARP to test this route"
        });
        var lines = new List<string> { message };
        if (result.Redirect is { } target)
            lines.Add(L.F("Redirect to {0}", L.Ltr(target)));
        if (result.FirstStatus is { } first)
            lines.Add(result.FirstRedirect is { } location
                ? L.F("First response: HTTP {0} → {1}", L.Number(first), L.Ltr(location))
                : L.F("First response: HTTP {0}", L.Number(first)));
        if (result.ElapsedMs is { } elapsed)
            lines.Add(L.F("{0} ms", L.Number(elapsed)));
        detail.Text = string.Join(Environment.NewLine, lines);
    }

    private async Task SaveGeminiRoutingAsync()
    {
        if (restoringProfile || CurrentProfile is not { } current)
            return;
        var replacement = current with { GeminiIpv6Only = geminiIpv6Only.Checked };
        if (!TryCommitProfiles(savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray()
        }, replaceItems: false))
            return;
        if (tunnel is not null && replacement.WarpEnabled)
            await ReconnectWithWarpAsync();
    }
}
