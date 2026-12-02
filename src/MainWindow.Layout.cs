namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private void BuildLayout()
    {
        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty,
            BackColor = DashboardTheme.Background
        };
        shell.ColumnStyles.Add(new(SizeType.Absolute, 180));
        shell.ColumnStyles.Add(new(SizeType.Percent, 100));
        shell.RowStyles.Add(new(SizeType.Percent, 100));
        shell.Controls.Add(BuildRail(), 0, 0);

        var pages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(25, 16, 25, 22) };
        overviewPage.Controls.Add(BuildOverviewPage());
        routingPage.Controls.Add(BuildRoutingPage());
        diagnosticsPage.Controls.Add(BuildDiagnosticsPage());
        subscriptionsPage.Controls.Add(BuildSubscriptionsPage());
        pages.Controls.AddRange([overviewPage, routingPage, diagnosticsPage, subscriptionsPage]);
        shell.Controls.Add(pages, 1, 0);
        Controls.Add(shell);
    }

    private Control BuildRail()
    {
        var rail = Stack(8);
        rail.Padding = new(13, 20, 13, 17);
        rail.BackColor = DashboardTheme.Rail;
        rail.RowStyles[6] = new(SizeType.Percent, 100);

        var image = windowIcon.ToBitmap();
        var mark = new PictureBox
        {
            Image = image, Size = new(33, 33), SizeMode = PictureBoxSizeMode.Zoom,
            Anchor = AnchorStyles.Left, Margin = new(3, 0, 0, 8)
        };
        mark.Disposed += (_, _) => image.Dispose();
        rail.Controls.Add(mark, 0, 0);
        var name = DashboardTheme.Label(L.T(DashboardTheme.AppName), 13, strong: true);
        name.Margin = new(3, 0, 0, 22);
        rail.Controls.Add(name, 0, 1);

        var navigation = new[] { overviewTabButton, routingTabButton, diagnosticsTabButton, subscriptionsTabButton };
        for (var index = 0; index < navigation.Length; index++)
        {
            var tab = index;
            var button = navigation[index];
            if (index == 0)
                button.Text = L.T("Connection");
            DashboardTheme.StyleTabButton(button, () => activeTab == tab);
            rail.Controls.Add(button, 0, index + 2);
        }

        DashboardTheme.StyleButton(menuButton, subtle: true);
        menuButton.Dock = DockStyle.Fill;
        menuButton.Margin = Padding.Empty;
        rail.Controls.Add(menuButton, 0, 7);
        return rail;
    }

    private Control BuildOverviewPage()
    {
        var page = Stack(3);
        page.RowStyles[1] = new(SizeType.Absolute, 193);
        page.RowStyles[2] = new(SizeType.Percent, 100);
        page.Controls.Add(PageHeader("Connection", statusPill), 0, 0);
        page.Controls.Add(BuildSession(), 0, 1);

        var metrics = Columns(69, 31);
        traffic.Margin = new(0, 0, 12, 0);
        metrics.Controls.Add(traffic, 0, 0);
        metrics.Controls.Add(BuildLatencyPanel(), 1, 0);
        page.Controls.Add(metrics, 0, 2);
        return page;
    }

    private Control BuildSession()
    {
        var surface = new DashboardCard(2, 1) { Margin = new(0, 0, 0, 14), Padding = new(17, 13, 17, 13) };
        surface.ColumnStyles.Add(new(SizeType.Percent, 54));
        surface.ColumnStyles.Add(new(SizeType.Percent, 46));
        surface.RowStyles.Add(new(SizeType.Percent, 100));

        var identity = Stack(4);
        identity.Margin = new(0, 0, 15, 0);
        identity.BackColor = DashboardTheme.Surface;
        identity.RowStyles[0] = new(SizeType.Absolute, 32);
        identity.RowStyles[1] = new(SizeType.Absolute, 40);
        identity.RowStyles[2] = new(SizeType.Absolute, 44);
        identity.RowStyles[3] = new(SizeType.Percent, 100);
        var profileHeader = Pair();
        profileHeader.Controls.Add(DashboardTheme.Label(L.T("Profile"), 11, strong: true), 0, 0);
        addProfile.AccessibleName = L.T("Add profile");
        profileMenuButton.AccessibleName = L.T("Edit profile");
        var profileActions = ActionRow(addProfile, profileMenuButton);
        profileActions.WrapContents = false;
        profileHeader.Controls.Add(profileActions, 1, 0);
        identity.Controls.Add(profileHeader, 0, 0);

        DashboardTheme.StyleDropdown(profiles);
        profiles.Margin = new(0, 3, 0, 8);
        identity.Controls.Add(profiles, 0, 1);
        DashboardTheme.StyleButton(connect, primary: true);
        connect.MinimumSize = new(0, 42);
        connect.Margin = new(0, 0, 0, 1);
        connect.Font = new("Segoe UI", 10.5f, FontStyle.Bold);
        identity.Controls.Add(connect, 0, 2);
        surface.Controls.Add(identity, 0, 0);

        var settings = Stack(3);
        settings.BackColor = DashboardTheme.Inset;
        settings.Padding = new(13, 6, 13, 5);
        for (var i = 0; i < 3; i++)
            settings.RowStyles[i] = new(SizeType.Percent, 100f / 3);
        settings.Controls.Add(SettingRow("WARP (AI & Spotify)", warpToggle, warpSubtext, warpQuickAction), 0, 0);
        settings.Controls.Add(SettingRow("Low latency", lowLatency, lowLatencySubtext), 0, 1);
        var routing = SettingRow("Split tunneling", splitQuickLink, splitSummary);
        settings.Controls.Add(routing, 0, 2);
        surface.Controls.Add(settings, 1, 0);
        return surface;
    }

    private static Control SettingRow(string caption, Control action, Label detail, Button? extra = null)
    {
        var row = Pair(2);
        row.Margin = new(0, 2, 0, 2);
        if (action is Button button)
        {
            DashboardTheme.StyleButton(button, subtle: true);
            button.MinimumSize = new(0, 25);
        }
        action.AccessibleName = L.T(caption);
        if (action is Button)
            action.AccessibleName += " · " + action.Text;
        action.Anchor = AnchorStyles.Right;
        action.Margin = Padding.Empty;
        row.Controls.Add(DashboardTheme.Label(L.T(caption), 9, strong: true), 0, 0);
        row.Controls.Add(action, 1, 0);
        detail.AutoSize = false;
        detail.AutoEllipsis = true;
        detail.Height = 17;
        detail.Dock = DockStyle.Fill;
        detail.Margin = new(0, 0, 3, 0);
        if (extra is null)
            row.SetColumnSpan(detail, 2);
        else
        {
            DashboardTheme.StyleButton(extra, subtle: true);
            extra.MinimumSize = new(0, 23);
            extra.Margin = Padding.Empty;
            row.Controls.Add(extra, 1, 1);
        }
        row.Controls.Add(detail, 0, 1);
        return row;
    }

    private Control BuildLatencyPanel()
    {
        var panel = new DashboardCard(1, 5) { Margin = Padding.Empty, Padding = new(13, 17, 13, 13) };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++)
            panel.RowStyles.Add(new(i == 3 ? SizeType.Percent : SizeType.AutoSize, i == 3 ? 100 : 0));
        panel.Controls.Add(DashboardTheme.Label(L.T("Latency"), 10, true), 0, 0);
        pingValue.Font = new("Consolas", 24, FontStyle.Bold);
        panel.Controls.Add(pingValue, 0, 1);
        panel.Controls.Add(pingMedian, 0, 2);
        pingStatus.MaximumSize = new(205, 0);
        pingStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        panel.Controls.Add(pingStatus, 0, 3);
        DashboardTheme.StyleButton(test);
        test.Dock = DockStyle.Fill;
        test.Margin = Padding.Empty;
        panel.Controls.Add(test, 0, 4);
        return panel;
    }

    private Control BuildRoutingPage()
    {
        var page = Stack(2);
        page.RowStyles[1] = new(SizeType.Percent, 100);
        page.Controls.Add(PageHeader("Routing"), 0, 0);
        var regions = Columns(47, 53);
        var split = new DashboardCard(1, 5) { Margin = new(0, 0, 12, 0) };
        split.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 5; i++)
            split.RowStyles.Add(new(i == 3 ? SizeType.Percent : SizeType.AutoSize, i == 3 ? 100 : 0));

        var heading = Pair();
        heading.Controls.Add(DashboardTheme.Label(L.T("Split tunneling"), 12, true), 0, 0);
        heading.Controls.Add(ActionRow(apps), 1, 0);
        split.Controls.Add(heading, 0, 0);
        mode.Items.AddRange([L.T("Tunnel all apps"), L.T("Only tunnel selected apps"), L.T("Bypass selected apps")]);
        mode.SelectedIndex = 0;
        DashboardTheme.StyleDropdown(mode);
        mode.Margin = new(0, 7, 0, 8);
        split.Controls.Add(mode, 0, 1);
        split.Controls.Add(appCount, 0, 2);
        DashboardTheme.StyleInput(appList);
        appList.Margin = new(0, 3, 0, 7);
        split.Controls.Add(appList, 0, 3);
        var note = DashboardTheme.Label(L.T("Choose which Windows apps use the VPN tunnel or bypass it directly."),
            9, color: DashboardTheme.Muted);
        note.MaximumSize = new(310, 0);
        split.Controls.Add(note, 0, 4);
        regions.Controls.Add(split, 0, 0);
        regions.Controls.Add(BuildWarpRoutingPanel(), 1, 0);
        page.Controls.Add(regions, 0, 1);
        return page;
    }

    private Control BuildWarpRoutingPanel()
    {
        var panel = new DashboardCard(1, 8) { Margin = Padding.Empty };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 8; i++)
            panel.RowStyles.Add(new(i == 6 ? SizeType.Percent : SizeType.AutoSize, i == 6 ? 100 : 0));
        var heading = Pair();
        heading.Controls.Add(DashboardTheme.Label(L.T("Cloudflare WARP"), 12, true), 0, 0);
        warpRoutingToggle.AccessibleName = L.T("Cloudflare WARP");
        warpRoutingToggle.Anchor = AnchorStyles.Right;
        heading.Controls.Add(warpRoutingToggle, 1, 0);
        panel.Controls.Add(heading, 0, 0);
        warpPill.Margin = new(0, 7, 0, 3);
        panel.Controls.Add(warpPill, 0, 1);
        warpDetail.MaximumSize = new(340, 0);
        panel.Controls.Add(warpDetail, 0, 2);
        panel.Controls.Add(ActionRow(warpFindIp, warpRegisterButton, warpConfigButton), 0, 3);

        DashboardTheme.StyleCheckBox(geminiIpv6Only);
        geminiIpv6Only.Margin = new(0, 7, 0, 5);
        panel.Controls.Add(geminiIpv6Only, 0, 4);

        var domainsHeader = Pair();
        domainsHeader.Controls.Add(DashboardTheme.Label(L.T("Extra WARP domains"), 9, true), 0, 0);
        domainsHeader.Controls.Add(ActionRow(saveWarpDomains), 1, 0);
        panel.Controls.Add(domainsHeader, 0, 5);
        DashboardTheme.StyleInput(warpDomains);
        warpDomains.Font = new("Consolas", 9.5f);
        warpDomains.Margin = new(0, 2, 0, 4);
        panel.Controls.Add(warpDomains, 0, 6);
        warpDomainsHint.Text = L.T("One domain per line, or separate domains with commas.");
        warpDomainsHint.MaximumSize = new(310, 0);
        panel.Controls.Add(warpDomainsHint, 0, 7);
        return panel;
    }

    private Control BuildDiagnosticsPage()
    {
        var page = Stack(4);
        page.RowStyles[2] = new(SizeType.Absolute, 184);
        page.RowStyles[3] = new(SizeType.Percent, 100);
        page.Controls.Add(PageHeader("Diagnostics"), 0, 0);

        var toolbar = Pair(2);
        toolbar.Margin = new(0, 0, 0, 12);
        toolbar.Controls.Add(DashboardTheme.Label(L.T("Gemini route comparison"), 13, true), 0, 0);
        routeStatus.MaximumSize = new(340, 0);
        toolbar.Controls.Add(routeStatus, 0, 1);
        DashboardTheme.StyleButton(compareRoutes, primary: true);
        compareRoutes.Margin = Padding.Empty;
        compareRoutes.Anchor = AnchorStyles.Right;
        toolbar.Controls.Add(compareRoutes, 1, 0);
        toolbar.SetRowSpan(compareRoutes, 2);
        page.Controls.Add(toolbar, 0, 1);

        var cards = Columns(50, 50);
        var left = BuildResultPanel("Base tunnel", "VLESS or VMess", baseResult, baseDetail);
        left.Margin = new(0, 0, 12, 0);
        cards.Controls.Add(left, 0, 0);
        cards.Controls.Add(BuildResultPanel("Cloudflare WARP", "Base tunnel → WARP", warpResult, warpResultDetail), 1, 0);
        page.Controls.Add(cards, 0, 2);

        var evidence = new DashboardCard(1, 5) { Margin = new(0, 12, 0, 0), Padding = new(14, 11, 14, 11) };
        evidence.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++)
            evidence.RowStyles.Add(new(SizeType.AutoSize));
        evidence.RowStyles.Add(new(SizeType.Percent, 100));
        evidence.Controls.Add(DashboardTheme.Label(L.T("Browser traffic"), 10, true), 0, 0);
        browserResult.MaximumSize = new(555, 0);
        evidence.Controls.Add(browserResult, 0, 1);
        var explanation = DashboardTheme.Label(L.T("Open Gemini in your browser to see the last route the engine observed."),
            9, color: DashboardTheme.Muted);
        explanation.MaximumSize = new(555, 0);
        evidence.Controls.Add(explanation, 0, 2);
        var limit = DashboardTheme.Label(L.T("These checks are signed out. A response alone cannot confirm account access."),
            9, color: DashboardTheme.Muted);
        limit.MaximumSize = new(555, 0);
        evidence.Controls.Add(limit, 0, 3);
        page.Controls.Add(evidence, 0, 3);
        return page;
    }

    private static DashboardCard BuildResultPanel(string name, string route, Label result, Label detail)
    {
        var panel = new DashboardCard(1, 4) { Margin = Padding.Empty };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 3; i++)
            panel.RowStyles.Add(new(SizeType.AutoSize));
        panel.RowStyles.Add(new(SizeType.Percent, 100));
        panel.Controls.Add(DashboardTheme.Label(L.T(name), 12, true), 0, 0);
        panel.Controls.Add(DashboardTheme.Label(L.T(route), 9, color: DashboardTheme.Muted), 0, 1);
        result.Font = new("Consolas", 23, FontStyle.Bold);
        result.Margin = new(0, 11, 0, 1);
        panel.Controls.Add(result, 0, 2);
        detail.MaximumSize = new(290, 0);
        detail.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        panel.Controls.Add(detail, 0, 3);
        return panel;
    }

    private static TableLayoutPanel PageHeader(string name, Control? accessory = null)
    {
        var heading = Pair();
        heading.Margin = new(0, 0, 0, 14);
        var label = DashboardTheme.Label(L.T(name), 25, true);
        label.Margin = Padding.Empty;
        heading.Controls.Add(label, 0, 0);
        if (accessory is not null)
        {
            accessory.Anchor = AnchorStyles.Right;
            accessory.Margin = Padding.Empty;
            heading.Controls.Add(accessory, 1, 0);
        }
        return heading;
    }

    private static TableLayoutPanel Stack(int rows)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows, Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < rows; i++)
            panel.RowStyles.Add(new(SizeType.AutoSize));
        return panel;
    }

    private static TableLayoutPanel Pair(int rows = 1)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = rows, AutoSize = true, Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new(SizeType.AutoSize));
        for (var i = 0; i < rows; i++)
            panel.RowStyles.Add(new(SizeType.AutoSize));
        return panel;
    }

    private static TableLayoutPanel Columns(float first, float second)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new(SizeType.Percent, first));
        panel.ColumnStyles.Add(new(SizeType.Percent, second));
        panel.RowStyles.Add(new(SizeType.Percent, 100));
        return panel;
    }

    private static FlowLayoutPanel ActionRow(params Button[] actions)
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty,
            BackColor = Color.Transparent
        };
        foreach (var action in actions)
        {
            DashboardTheme.StyleButton(action, subtle: true);
            action.Margin = new(0, 2, 5, 2);
            action.Padding = new(6, 1, 6, 1);
            row.Controls.Add(action);
        }
        return row;
    }

    private void SelectTab(int index)
    {
        activeTab = index;
        overviewPage.Visible = index == 0;
        routingPage.Visible = index == 1;
        diagnosticsPage.Visible = index == 2;
        subscriptionsPage.Visible = index == 3;
        overviewTabButton.Invalidate();
        routingTabButton.Invalidate();
        diagnosticsTabButton.Invalidate();
        subscriptionsTabButton.Invalidate();
        RefreshControls();
    }
}
