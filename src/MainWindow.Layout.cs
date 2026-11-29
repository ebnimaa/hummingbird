namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private readonly Label appCount = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button languageButton = new() { Text = L.Persian ? "English" : "فارسی", AutoSize = true };
    private readonly Button logsButton = new() { Text = L.T("Logs"), AutoSize = true };

    private void BuildDashboard()
    {
        DashboardTheme.StyleButton(addProfile);
        DashboardTheme.StyleButton(editProfile);
        DashboardTheme.StyleButton(removeProfile);
        DashboardTheme.StyleButton(chooseApps);
        DashboardTheme.StyleButton(test);
        DashboardTheme.StyleButton(connect, primary: true);
        connect.Dock = DockStyle.Fill;
        connect.MinimumSize = new Size(0, 46);
        connect.Margin = new Padding(0, 9, 0, 2);
        connect.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        DashboardTheme.StyleDropdown(profiles);
        DashboardTheme.StyleDropdown(mode);
        profiles.Margin = mode.Margin = new Padding(0, 5, 0, 6);
        apps.Margin = new Padding(0, 7, 0, 8);
        DashboardTheme.StyleInput(apps);
        apps.BorderStyle = BorderStyle.None;
        apps.SelectionMode = SelectionMode.None;
        DashboardTheme.StyleCheckBox(lowLatency);
        lowLatency.Margin = new Padding(0, 7, 0, 1);
        DashboardTheme.StyleCheckBox(warp);
        DashboardTheme.StyleButton(warpSetup);
        warp.Margin = new Padding(0, 7, 0, 1);
        warpSetup.Margin = new Padding(0, 2, 0, 2);
        splitInfo.MaximumSize = new Size(280, 0);
        samples.MaximumSize = new Size(350, 0);
        probeSummary.MaximumSize = new Size(350, 0);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(25, 16, 25, 24)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildHeader(), 0, 0);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 312));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(body, 0, 1);
        Controls.Add(root);

        var controls = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 16, 0)
        };
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        controls.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        controls.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        controls.Controls.Add(BuildProfileCard(), 0, 0);
        controls.Controls.Add(BuildRoutingCard(), 0, 1);
        body.Controls.Add(controls, 0, 0);

        var metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        metrics.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        graph.Margin = new Padding(0, 0, 0, 14);
        metrics.Controls.Add(graph, 0, 0);
        metrics.Controls.Add(BuildLatencyCard(), 0, 1);
        body.Controls.Add(metrics, 1, 0);
    }

    private Control BuildHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, 0, 0, 16)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var image = windowIcon.ToBitmap();
        var brand = new PictureBox
        {
            Image = image, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(38, 38),
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 10, 0)
        };
        brand.Disposed += (_, _) => image.Dispose();
        header.Controls.Add(brand, 0, 0);
        header.Controls.Add(DashboardTheme.Label(L.T(DashboardTheme.AppName), 24, true), 1, 0);
        status.Margin = new Padding(0, 0, 12, 0);
        status.Padding = new Padding(10, 7, 10, 7);
        header.Controls.Add(status, 2, 0);
        DashboardTheme.StyleButton(logsButton);
        logsButton.Anchor = AnchorStyles.Right;
        logsButton.Margin = new Padding(0, 0, 7, 0);
        logsButton.Click += (_, _) => ShowLogs();
        header.Controls.Add(logsButton, 3, 0);
        var hide = new Button { Text = L.T("Hide to tray"), Anchor = AnchorStyles.Right };
        DashboardTheme.StyleButton(hide);
        hide.Margin = new Padding(0, 0, 7, 0);
        hide.Click += (_, _) => HideToTray();
        header.Controls.Add(hide, 4, 0);
        DashboardTheme.StyleButton(languageButton);
        languageButton.AccessibleName = L.T("Change language") + " · " + languageButton.Text;
        languageButton.Margin = Padding.Empty;
        languageButton.Anchor = AnchorStyles.Right;
        languageButton.Click += (_, _) => ChangeLanguage();
        header.Controls.Add(languageButton, 5, 0);
        return header;
    }

    private Control BuildProfileCard()
    {
        var card = new DashboardCard(1, 6) { AutoSize = true, Margin = new Padding(0, 0, 0, 14) };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.Controls.Add(profileLabel, 0, 0);
        card.Controls.Add(profiles, 0, 1);
        card.Controls.Add(Buttons(addProfile, editProfile, removeProfile), 0, 2);
        card.Controls.Add(lowLatency, 0, 3);
        var warpRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
        };
        warpRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        warpRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        warpRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        warp.Dock = DockStyle.Fill;
        warpSetup.Anchor = AnchorStyles.Right;
        warpRow.Controls.Add(warp, 0, 0);
        warpRow.Controls.Add(warpSetup, 1, 0);
        card.Controls.Add(warpRow, 0, 4);
        card.Controls.Add(connect, 0, 5);
        return card;
    }

    private Control BuildRoutingCard()
    {
        var card = new DashboardCard(2, 4) { Margin = Padding.Empty };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.Controls.Add(DashboardTheme.Label(L.T("Split tunneling"), 12, true), 0, 0);
        chooseApps.Anchor = AnchorStyles.Right;
        chooseApps.Margin = new Padding(0, 0, 0, 2);
        card.Controls.Add(chooseApps, 1, 0);
        card.Controls.Add(mode, 0, 1);
        card.SetColumnSpan(mode, 2);
        var appList = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(8, 3, 8, 0), Margin = new Padding(0, 2, 0, 3), BackColor = DashboardTheme.Input
        };
        appList.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        appList.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        appList.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        appList.Controls.Add(appCount, 0, 0);
        appList.Controls.Add(apps, 0, 1);
        card.Controls.Add(appList, 0, 2);
        card.SetColumnSpan(appList, 2);
        card.Controls.Add(splitInfo, 0, 3);
        card.SetColumnSpan(splitInfo, 2);
        return card;
    }

    private Control BuildLatencyCard()
    {
        var card = new DashboardCard(2, 4) { AutoSize = true, Margin = Padding.Empty };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = DashboardTheme.Label(L.T("Latency to Google"), 12, true);
        card.Controls.Add(heading, 0, 0);
        test.Anchor = AnchorStyles.Right;
        test.Margin = Padding.Empty;
        card.Controls.Add(test, 1, 0);
        card.Controls.Add(latency, 0, 1);
        card.SetColumnSpan(latency, 2);
        card.Controls.Add(samples, 0, 2);
        card.SetColumnSpan(samples, 2);
        card.Controls.Add(probeSummary, 0, 3);
        card.SetColumnSpan(probeSummary, 2);
        return card;
    }

    private static TableLayoutPanel Buttons(params Button[] buttons)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = buttons.Length, RowCount = 1,
            Margin = Padding.Empty, BackColor = Color.Transparent
        };
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (var i = 0; i < buttons.Length; i++)
        {
            var button = buttons[i];
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 40 : 60f / (buttons.Length - 1)));
            button.AutoSize = false;
            button.Dock = DockStyle.Fill;
            button.Padding = new Padding(3, 1, 3, 1);
            button.Margin = new Padding(0, 2, i < buttons.Length - 1 ? 6 : 0, 2);
            row.Controls.Add(button, i, 0);
        }
        return row;
    }
}
