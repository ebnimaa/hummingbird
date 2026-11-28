namespace LinkTunnel;

internal sealed class AppPicker : Form
{
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "Search apps and games", AccessibleName = "Search apps and games" };
    private readonly ListView list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, CheckBoxes = true,
        HideSelection = false, AccessibleName = "Installed apps and games"
    };
    private readonly Label status = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Dictionary<string, AppTarget> selected;
    private readonly Func<Task<AppTarget[]>> discover;
    private AppTarget[] catalog = [];
    private bool refreshing;
    private bool loaded;

    public AppTarget[] Selection => selected.Values.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public AppPicker(IEnumerable<AppTarget> initial, Func<Task<AppTarget[]>>? discover = null)
    {
        this.discover = discover ?? AppCatalog.DiscoverAsync;
        selected = initial.ToDictionary(app => app.Pattern, StringComparer.OrdinalIgnoreCase);
        Text = "Apps";
        ClientSize = new Size(660, 490);
        MinimumSize = new Size(510, 360);
        Font = new Font("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        DashboardTheme.StyleInput(search);
        DashboardTheme.StyleInput(list);
        status.ForeColor = DashboardTheme.Muted;
        search.Margin = new Padding(0, 6, 0, 10);
        list.Margin = new Padding(0, 0, 0, 7);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        list.Columns.Add("App or game", 460);
        list.Columns.Add("Type", 130);
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) =>
        {
            using var background = new SolidBrush(DashboardTheme.Surface);
            using var border = new Pen(DashboardTheme.Border);
            e.Graphics.FillRectangle(background, e.Bounds);
            e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", list.Font, Rectangle.Inflate(e.Bounds, -6, 0),
                DashboardTheme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        list.DrawItem += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) => e.DrawDefault = true;
        var ok = new Button { Text = "Apply selection", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        DashboardTheme.StyleButton(ok, primary: true);
        DashboardTheme.StyleButton(cancel);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange([ok, cancel]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(DashboardTheme.Label("Apps and games", 17, true), 0, 0);
        layout.Controls.Add(search, 0, 1);
        layout.Controls.Add(list, 0, 2);
        layout.Controls.Add(status, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);
        CancelButton = cancel;
        ActiveControl = search;

        list.SizeChanged += (_, _) => ResizeColumns();
        list.ItemCheck += (_, e) =>
        {
            if (refreshing || list.Items[e.Index].Tag is not AppTarget app)
                return;
            if (e.NewValue == CheckState.Checked)
                selected[app.Pattern] = app;
            else
                selected.Remove(app.Pattern);
            UpdateStatus();
        };
        search.TextChanged += (_, _) => RebuildList();
        Shown += async (_, _) =>
        {
            ResizeColumns();
            await LoadAppsAsync();
        };
        RebuildList();
    }

    private void ResizeColumns() =>
        list.Columns[0].Width = Math.Max(100, list.ClientSize.Width - list.Columns[1].Width - 3);

    private async Task LoadAppsAsync()
    {
        AppTarget[] found;
        try { found = await discover(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
        {
            if (!IsDisposed)
                status.Text = "Could not scan for apps. Close Apps and try again.";
            return;
        }
        if (IsDisposed)
            return;
        catalog = found.Concat(selected.Values).DistinctBy(app => app.Pattern, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        loaded = true;
        RebuildList();
    }

    private void RebuildList()
    {
        var term = search.Text.Trim();
        refreshing = true;
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            foreach (var app in (loaded ? catalog : selected.Values.AsEnumerable()).Where(app => app.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || app.Kind.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            {
                var row = new ListViewItem([app.Name, app.Kind]) { Tag = app };
                list.Items.Add(row);
                row.Checked = selected.ContainsKey(app.Pattern);
            }
        }
        finally
        {
            list.EndUpdate();
            refreshing = false;
        }
        ResizeColumns();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        status.Text = loaded ? $"{selected.Count} selected · {list.Items.Count} shown" : "Finding installed apps and games…";
    }
}
