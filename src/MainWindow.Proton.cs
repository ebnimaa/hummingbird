namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private readonly Button warpProviderButton = new() { Text = L.T("Cloudflare WARP") };
    private readonly Button protonProviderButton = new() { Text = L.T("Proton VPN") };
    private readonly Button secondHopSettings = new() { Text = L.T("Configure") };
    private readonly Label secondHopSummary = DashboardTheme.Label("", 8.5f, color: DashboardTheme.Muted);
    private readonly Label protonConnection = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label protonAddressFamilies = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly CheckBox protonIpv6 = new() { Text = L.T("Allow IPv6 through Proton"), AutoSize = true };
    private Control? warpProviderPanel;
    private Control? protonProviderPanel;
    private bool showingProton;
    private Guid? providerProfileId;
    private bool? providerProtonEnabled;
    private readonly ToggleSwitch protonToggle = new() { AccessibleName = L.T("Proton VPN") };
    private readonly Label protonDetail = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button importProton = new() { Text = L.T("Import .conf…") };
    private readonly Button removeProton = new() { Text = L.T("Remove") };

    private void WireProton()
    {
        warpProviderButton.Click += (_, _) => ShowProvider(false);
        protonProviderButton.Click += (_, _) => ShowProvider(true);
        secondHopSettings.Click += (_, _) => SelectTab(1);
        importProton.Click += async (_, _) => await RunSecondHopActionAsync(ImportProtonAsync);
        removeProton.Click += async (_, _) => await RunSecondHopActionAsync(RemoveProtonAsync);
        protonToggle.CheckedChanged += async (_, _) => await RunSecondHopActionAsync(ToggleProtonAsync);
        protonIpv6.CheckedChanged += async (_, _) => await RunSecondHopActionAsync(SaveProtonIpv6Async);

    }

    private Control BuildProtonPanel()
    {
        var card = new DashboardCard(1, 7)
        {
            Margin = Padding.Empty, Padding = new(18)
        };
        card.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var index = 0; index < 7; index++)
            card.RowStyles.Add(new(index == 6 ? SizeType.Percent : SizeType.AutoSize, index == 6 ? 100 : 0));
        var heading = Pair();
        heading.Controls.Add(DashboardTheme.Label(L.T("Proton VPN"), 12, true), 0, 0);
        protonToggle.Anchor = AnchorStyles.Right;
        heading.Controls.Add(protonToggle, 1, 0);
        card.Controls.Add(heading, 0, 0);
        protonDetail.MaximumSize = new(295, 0);
        card.Controls.Add(protonDetail, 0, 1);
        card.Controls.Add(ActionRow(importProton, removeProton), 0, 2);
        protonConnection.MaximumSize = new(295, 0);
        protonConnection.Margin = new(0, 18, 0, 6);
        card.Controls.Add(protonConnection, 0, 3);
        protonAddressFamilies.MaximumSize = new(295, 0);
        card.Controls.Add(protonAddressFamilies, 0, 4);
        DashboardTheme.StyleCheckBox(protonIpv6);
        protonIpv6.Margin = new(0, 14, 0, 0);
        card.Controls.Add(protonIpv6, 0, 5);
        return card;
    }

    private void ShowProvider(bool proton)
    {
        showingProton = proton;
        if (warpProviderPanel is not null)
            warpProviderPanel.Visible = !proton;
        if (protonProviderPanel is not null)
            protonProviderPanel.Visible = proton;
        warpProviderButton.Invalidate();
        protonProviderButton.Invalidate();
    }

    private void RestoreProviderPanel(SavedProfile? profile)
    {
        var enabled = profile?.ProtonEnabled == true;
        if (providerProfileId == profile?.Id && providerProtonEnabled == enabled)
            return;
        providerProfileId = profile?.Id;
        providerProtonEnabled = enabled;
        ShowProvider(enabled);
    }

    private void RefreshProtonControls(SavedProfile? profile, bool ready)
    {
        var config = profile?.Proton;
        protonIpv6.Enabled = ready && config?.HasIpv6() == true;
        secondHopSettings.Enabled = profile is not null && !exitRequested;
        secondHopSummary.Text = L.T(profile?.ProtonEnabled == true ? "Proton VPN"
            : profile?.WarpEnabled == true ? "Cloudflare WARP"
            : HasPendingWarp(profile) ? "WARP · Will register on connect" : "Off");
        importProton.Enabled = ready && profilesAvailable && profile is not null;
        protonToggle.Enabled = removeProton.Enabled = ready && config is not null;
        protonDetail.Text = config is null ? L.T("Import a WireGuard config from your Proton account.")
            : profile?.ProtonEnabled == true ? L.T("Selected for AI sites and Spotify. Requires UDP.")
            : L.T("Proton config saved. Turn it on to use it.");
        protonConnection.Text = config is null
            ? L.T("Download a WireGuard configuration from Proton VPN, then import it here.")
            : L.F("Server {0}", L.Ltr(config.Endpoint));
        protonAddressFamilies.Text = config is null ? "" : L.T(config.HasIpv6()
            ? config.Ipv6Enabled ? "IPv4 and IPv6 enabled" : "IPv4 enabled · IPv6 available" : "IPv4 available");
    }

    private async Task ImportProtonAsync()
    {
        if (CurrentProfile is not { } current)
            return;
        using var picker = new OpenFileDialog
        {
            Title = L.T("Import Proton VPN configuration"),
            Filter = L.T("WireGuard configurations (*.conf)|*.conf"),
            CheckFileExists = true
        };
        DialogResult selection;
        dialogOpen = true;
        RefreshControls();
        try { selection = picker.ShowDialog(this); }
        finally
        {
            dialogOpen = false;
            RefreshControls();
        }
        if (selection != DialogResult.OK || exitRequested)
            return;
        try
        {
            const int maxConfigChars = 16 * 1024;
            using var reader = new StreamReader(picker.FileName);
            var buffer = new char[maxConfigChars + 1];
            try
            {
                var count = await reader.ReadBlockAsync(buffer.AsMemory());
                if (count > maxConfigChars)
                    throw new FormatException(L.T("The WireGuard config is too large."));
                var config = ProtonProfile.Parse(new string(buffer, 0, count)) with
                {
                    Ipv6Enabled = current.Proton?.Ipv6Enabled == true
                };
                await ApplyProtonAsync(current, config, enabled: true);
            }
            finally { Array.Clear(buffer); }
        }
        catch (FormatException error)
        {
            ReportConnectionError(L.T("Could not import Proton VPN"), error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ReportConnectionError(L.T("Could not import Proton VPN"), L.T("Could not read the WireGuard file."));
        }
    }

    private Task ToggleProtonAsync() => CurrentProfile is { Proton: { } config } current
        ? ApplyProtonAsync(current, config, protonToggle.Checked) : Task.CompletedTask;

    private Task SaveProtonIpv6Async() => CurrentProfile is { Proton: { } config } current
        ? ApplyProtonAsync(current, config with { Ipv6Enabled = protonIpv6.Checked }, current.ProtonEnabled)
        : Task.CompletedTask;

    private Task RemoveProtonAsync() => CurrentProfile is { Proton: not null } current
        ? ApplyProtonAsync(current, null, enabled: false) : Task.CompletedTask;

    private async Task ApplyProtonAsync(SavedProfile current, ProtonProfile? config, bool enabled)
    {
        if (exitRequested)
            return;
        var replacement = current with
        {
            Proton = config,
            ProtonEnabled = enabled,
            WarpEnabled = !enabled && current.WarpEnabled
        };
        if (!TryCommitProfiles(savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray()
        }, replaceItems: false))
            return;
        if (enabled && pendingWarpProfileId == current.Id)
        {
            pendingWarpProfileId = null;
            ShowSavedProfiles(replaceItems: false);
        }
        if (tunnel is not null && (current.ProtonEnabled || enabled))
            await ReconnectForSecondHopAsync(L.T("Applying Proton VPN…"));
    }
}
