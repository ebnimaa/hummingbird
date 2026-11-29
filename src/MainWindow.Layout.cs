namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private void BuildLayout()
    {
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(22, 14, 22, 18), BackColor = DashboardTheme.Background
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        body.Controls.Add(BuildHeader(), 0, 0);

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DashboardTheme.Background,
            Margin = new Padding(0, 12, 0, 0)
        };
        BuildOverviewPage();
        BuildRoutingPage();
        contentHost.Controls.Add(routingPage);
        contentHost.Controls.Add(overviewPage);
        body.Controls.Add(contentHost, 0, 1);

        Controls.Add(body);
    }

    private Control BuildHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));

        var brand = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        var mark = new PictureBox
        {
            Image = DashboardTheme.LoadIcon(32).ToBitmap(), Size = new Size(32, 32),
            SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 2, 10, 0)
        };
        var title = DashboardTheme.Label(DashboardTheme.AppName, 15.5f, strong: true);
        title.Margin = new Padding(0, 3, 10, 0);
        statusPill.Margin = new Padding(4, 4, 0, 0);
        brand.Controls.AddRange([mark, title, statusPill]);

        var navPill = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None,
            BackColor = DashboardTheme.Input, Padding = new Padding(4, 3, 4, 3), Margin = new Padding(0)
        };
        navPill.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var shape = DashboardTheme.Rounded(new RectangleF(.5f, .5f, navPill.Width - 1.5f, navPill.Height - 1.5f), 10);
            using var pen = new Pen(DashboardTheme.Border);
            e.Graphics.DrawPath(pen, shape);
        };
        DashboardTheme.StyleTabButton(overviewTabButton, () => activeTab == 0);
        DashboardTheme.StyleTabButton(routingTabButton, () => activeTab == 1);
        navPill.Controls.AddRange([overviewTabButton, routingTabButton]);

        var right = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        DashboardTheme.StyleButton(menuButton);
        menuButton.MinimumSize = new Size(38, 34);
        menuButton.Padding = new Padding(8, 0, 8, 0);
        menuButton.Margin = new Padding(0);
        right.Controls.Add(menuButton);

        header.Controls.Add(brand, 0, 0);
        header.Controls.Add(navPill, 1, 0);
        header.Controls.Add(right, 2, 0);
        return header;
    }

    private void BuildOverviewPage()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 348));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = DashboardTheme.Background, Margin = new Padding(0, 0, 14, 0)
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.Controls.Add(BuildConnectionCard(), 0, 0);
        left.Controls.Add(BuildQuickControlsCard(), 0, 1);

        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.Controls.Add(BuildTrafficCard(), 0, 0);
        right.Controls.Add(BuildLatencyCard(), 0, 1);

        grid.Controls.Add(left, 0, 0);
        grid.Controls.Add(right, 1, 0);
        overviewPage.Controls.Add(grid);
    }

    private Control BuildConnectionCard()
    {
        var card = new DashboardCard(1, 3) { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 14) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 0, 0, 6)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(DashboardTheme.Label(L.T("Profile"), 11, strong: true), 0, 0);

        var profileActions = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0)
        };
        DashboardTheme.StyleButton(addProfile, subtle: true);
        addProfile.MinimumSize = new Size(32, 28);
        addProfile.Padding = new Padding(6, 0, 6, 0);
        addProfile.Margin = new Padding(0, 0, 4, 0);
        DashboardTheme.StyleButton(profileMenuButton, subtle: true);
        profileMenuButton.MinimumSize = new Size(32, 28);
        profileMenuButton.Padding = new Padding(6, 0, 6, 0);
        profileMenuButton.Margin = new Padding(0);
        profileActions.Controls.AddRange([addProfile, profileMenuButton]);
        header.Controls.Add(profileActions, 1, 0);

        DashboardTheme.StyleDropdown(profiles);
        profiles.Margin = new Padding(0, 2, 0, 12);

        DashboardTheme.StyleButton(connect, primary: true);
        connect.MinimumSize = new Size(0, 46);
        connect.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        connect.Margin = new Padding(0, 2, 0, 2);

        card.Controls.Add(header, 0, 0);
        card.Controls.Add(profiles, 0, 1);
        card.Controls.Add(connect, 0, 2);
        return card;
    }

    private Control BuildQuickControlsCard()
    {
        var card = new DashboardCard(1, 6) { Margin = new Padding(0) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = DashboardTheme.Label(L.T("Quick controls"), 11, strong: true);
        heading.Margin = new Padding(0, 0, 0, 10);
        card.Controls.Add(heading, 0, 0);

        // WARP row
        var warpRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0)
        };
        warpRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        warpRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        warpRow.Controls.Add(DashboardTheme.Label(L.T("WARP (AI & Spotify)"), 10, strong: true), 0, 0);
        warpToggle.Anchor = AnchorStyles.Right;
        warpToggle.Margin = new Padding(8, 2, 0, 0);
        warpRow.Controls.Add(warpToggle, 1, 0);

        warpSubtext.MaximumSize = new Size(210, 0);
        warpSubtext.Margin = new Padding(0, 2, 6, 0);
        warpRow.Controls.Add(warpSubtext, 0, 1);
        DashboardTheme.StyleButton(warpQuickAction, subtle: true);
        warpQuickAction.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        warpQuickAction.MinimumSize = new Size(0, 26);
        warpQuickAction.Padding = new Padding(8, 0, 8, 0);
        warpQuickAction.Margin = new Padding(0, 2, 0, 0);
        warpQuickAction.Anchor = AnchorStyles.Right;
        warpRow.Controls.Add(warpQuickAction, 1, 1);
        card.Controls.Add(warpRow, 0, 1);

        card.Controls.Add(DashboardTheme.DividerLine(), 0, 2);

        // Low latency row
        var muxRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0)
        };
        muxRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        muxRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        muxRow.Controls.Add(DashboardTheme.Label(L.T("Low latency"), 10, strong: true), 0, 0);
        lowLatency.Anchor = AnchorStyles.Right;
        lowLatency.Margin = new Padding(8, 2, 0, 0);
        muxRow.Controls.Add(lowLatency, 1, 0);
        lowLatencySubtext.Margin = new Padding(0, 2, 0, 0);
        muxRow.Controls.Add(lowLatencySubtext, 0, 1);
        muxRow.SetColumnSpan(lowLatencySubtext, 2);
        card.Controls.Add(muxRow, 0, 3);

        card.Controls.Add(DashboardTheme.DividerLine(), 0, 4);

        // Split tunnel summary row
        var splitRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0)
        };
        splitRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        splitRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        splitRow.Controls.Add(DashboardTheme.Label(L.T("Split tunneling"), 10, strong: true), 0, 0);
        DashboardTheme.StyleButton(splitQuickLink, subtle: true);
        splitQuickLink.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        splitQuickLink.MinimumSize = new Size(0, 26);
        splitQuickLink.Padding = new Padding(8, 0, 8, 0);
        splitQuickLink.Margin = new Padding(0);
        splitQuickLink.Anchor = AnchorStyles.Right;
        splitRow.Controls.Add(splitQuickLink, 1, 0);
        splitSummary.Margin = new Padding(0, 2, 0, 0);
        splitRow.Controls.Add(splitSummary, 0, 1);
        splitRow.SetColumnSpan(splitSummary, 2);
        card.Controls.Add(splitRow, 0, 5);

        return card;
    }

    private Control BuildTrafficCard()
    {
        var card = new DashboardCard(1, 2) { Margin = new Padding(0, 0, 0, 14) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(DashboardTheme.Label(L.T("Live traffic"), 11, strong: true), 0, 0);
        card.Controls.Add(traffic, 0, 1);
        return card;
    }

    private Control BuildLatencyCard()
    {
        var card = new DashboardCard(3, 1) { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var left = new TableLayoutPanel
        {
            AutoSize = true, ColumnCount = 1, RowCount = 2,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 0, 18, 0)
        };
        left.Controls.Add(DashboardTheme.Label(L.T("Latency"), 9.5f, strong: true, DashboardTheme.Muted), 0, 0);
        pingValue.Margin = new Padding(0);
        left.Controls.Add(pingValue, 0, 1);

        var center = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, AutoSize = true,
            BackColor = DashboardTheme.Surface, Anchor = AnchorStyles.Left, Margin = new Padding(0)
        };
        pingMedian.Margin = new Padding(0, 6, 0, 2);
        pingStatus.Margin = new Padding(0, 0, 0, 2);
        center.Controls.Add(pingMedian, 0, 0);
        center.Controls.Add(pingStatus, 0, 1);

        DashboardTheme.StyleButton(test);
        test.Anchor = AnchorStyles.Right;
        test.Margin = new Padding(12, 0, 0, 0);

        card.Controls.Add(left, 0, 0);
        card.Controls.Add(center, 1, 0);
        card.Controls.Add(test, 2, 0);
        return card;
    }

    private void BuildRoutingPage()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = DashboardTheme.Background, Margin = new Padding(0)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        grid.Controls.Add(BuildSplitRoutingCard(), 0, 0);
        grid.Controls.Add(BuildWarpRoutingCard(), 1, 0);
        routingPage.Controls.Add(grid);
    }

    private Control BuildSplitRoutingCard()
    {
        var card = new DashboardCard(1, 5) { Margin = new Padding(0, 0, 7, 0) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(DashboardTheme.Label(L.T("Split tunneling"), 12, strong: true), 0, 0);
        DashboardTheme.StyleButton(apps);
        apps.Margin = new Padding(0);
        header.Controls.Add(apps, 1, 0);

        mode.Items.AddRange([
            L.T("Tunnel all apps"),
            L.T("Only tunnel selected apps"),
            L.T("Bypass selected apps")
        ]);
        mode.SelectedIndex = 0;
        DashboardTheme.StyleDropdown(mode);
        mode.Margin = new Padding(0, 0, 0, 8);

        appCount.Margin = new Padding(0, 0, 0, 6);

        DashboardTheme.StyleInput(appList);
        appList.Margin = new Padding(0, 0, 0, 8);

        var note = DashboardTheme.Label(
            L.T("Choose which Windows apps use the VPN tunnel or bypass it directly."),
            8.5f, color: DashboardTheme.Muted);
        note.MaximumSize = new Size(440, 0);

        card.Controls.Add(header, 0, 0);
        card.Controls.Add(mode, 0, 1);
        card.Controls.Add(appCount, 0, 2);
        card.Controls.Add(appList, 0, 3);
        card.Controls.Add(note, 0, 4);
        return card;
    }

    private Control BuildWarpRoutingCard()
    {
        var card = new DashboardCard(1, 6) { Margin = new Padding(7, 0, 0, 0) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(DashboardTheme.Label(L.T("WARP layer"), 12, strong: true), 0, 0);
        warpRoutingToggle.Anchor = AnchorStyles.Right;
        warpRoutingToggle.Margin = new Padding(8, 2, 0, 0);
        header.Controls.Add(warpRoutingToggle, 1, 0);

        var statusBox = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, AutoSize = true,
            BackColor = DashboardTheme.Input, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 0, 0, 10)
        };
        statusBox.Paint += (_, e) =>
        {
            using var pen = new Pen(DashboardTheme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, statusBox.Width - 1, statusBox.Height - 1);
        };
        warpPill.Margin = new Padding(0, 0, 0, 6);
        warpDetail.MaximumSize = new Size(420, 0);
        warpDetail.Margin = new Padding(0);
        statusBox.Controls.Add(warpPill, 0, 0);
        statusBox.Controls.Add(warpDetail, 0, 1);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 0, 0, 10)
        };
        DashboardTheme.StyleButton(warpFindIp, primary: true);
        DashboardTheme.StyleButton(warpRegisterButton);
        DashboardTheme.StyleButton(warpConfigButton);
        actions.Controls.AddRange([warpFindIp, warpRegisterButton, warpConfigButton]);

        var domainsHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            BackColor = DashboardTheme.Surface, Margin = new Padding(0, 4, 0, 4)
        };
        domainsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        domainsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        domainsHeader.Controls.Add(DashboardTheme.Label(L.T("Extra WARP domains"), 10, strong: true), 0, 0);
        DashboardTheme.StyleButton(saveWarpDomains, subtle: true);
        saveWarpDomains.MinimumSize = new Size(0, 28);
        saveWarpDomains.Margin = new Padding(0);
        domainsHeader.Controls.Add(saveWarpDomains, 1, 0);

        DashboardTheme.StyleInput(warpDomains);
        warpDomains.Font = new Font("Consolas", 9.5f);
        warpDomains.Margin = new Padding(0, 2, 0, 6);

        warpDomainsHint.Text = L.T("AI services (Gemini, ChatGPT, Claude, etc.) and Spotify are routed automatically. Add extra domains separated by commas or new lines.");
        warpDomainsHint.MaximumSize = new Size(440, 0);

        card.Controls.Add(header, 0, 0);
        card.Controls.Add(statusBox, 0, 1);
        card.Controls.Add(actions, 0, 2);
        card.Controls.Add(domainsHeader, 0, 3);
        card.Controls.Add(warpDomains, 0, 4);
        card.Controls.Add(warpDomainsHint, 0, 5);
        return card;
    }

    private void SelectTab(int index)
    {
        activeTab = index;
        overviewPage.Visible = index == 0;
        routingPage.Visible = index == 1;
        overviewTabButton.Invalidate();
        routingTabButton.Invalidate();
    }
}
