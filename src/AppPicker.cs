using System.Diagnostics;

namespace LinkTunnel;

internal sealed class AppPicker : Form
{
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("Search apps and games"), AccessibleName = L.T("Search apps and games") };
    private readonly ListView list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, CheckBoxes = true,
        HideSelection = false, AccessibleName = L.T("Installed apps and games")
    };
    private readonly Label status = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly CheckBox selectedOnly = new() { Text = L.T("Selected only"), AutoSize = true };
    private readonly Button clearSelection = new() { Text = L.T("Clear selection"), AutoSize = true };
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
        Text = L.T("Apps");
        ClientSize = new Size(720, 560);
        MinimumSize = new Size(620, 440);
        Font = new Font("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        list.RightToLeftLayout = L.Persian;
        DashboardTheme.StyleInput(list);
        list.BorderStyle = BorderStyle.None;
        DashboardTheme.StyleCheckBox(selectedOnly);
        DashboardTheme.StyleButton(clearSelection, subtle: true);
        status.ForeColor = DashboardTheme.Muted;
        list.Margin = new Padding(0, 0, 0, 7);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MinimizeBox = false;

        list.Columns.Add(L.T("App or game"), 460);
        list.Columns.Add(L.T("Type"), 130);
        list.OwnerDraw = true;
        list.DrawColumnHeader += (_, e) =>
        {
            using var background = new SolidBrush(DashboardTheme.Surface);
            using var border = new Pen(DashboardTheme.Border);
            e.Graphics.FillRectangle(background, e.Bounds);
            e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", list.Font, Rectangle.Inflate(e.Bounds, -6, 0),
                DashboardTheme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (L.Persian ? TextFormatFlags.RightToLeft : 0));
        };
        list.DrawItem += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) => e.DrawDefault = true;

        var browseExe = new Button { Text = L.T("Browse .exe…"), AutoSize = true };
        var browseFolder = new Button { Text = L.T("Browse folder…"), AutoSize = true };
        var ok = new Button { Text = L.T("Apply selection"), AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = L.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        DashboardTheme.StyleButton(browseExe);
        DashboardTheme.StyleButton(browseFolder);
        DashboardTheme.StyleButton(ok, primary: true);
        DashboardTheme.StyleButton(cancel);
        browseExe.Click += (_, _) => BrowseForExecutable();
        browseFolder.Click += (_, _) => BrowseForFolder();

        var browseGroup = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        browseGroup.Controls.AddRange([browseExe, browseFolder]);
        var confirmGroup = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft };
        confirmGroup.Controls.AddRange([ok, cancel]);
        var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 6, 0, 0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.Controls.Add(browseGroup, 0, 0);
        buttons.Controls.Add(confirmGroup, 1, 0);

        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new(0, 0, 0, 6) };
        filters.Controls.AddRange([selectedOnly, clearSelection]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(18) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(DashboardTheme.Label(L.T("Apps and games"), 17, true), 0, 0);
        layout.Controls.Add(DashboardTheme.InputFrame(search), 0, 1);
        layout.Controls.Add(filters, 0, 2);
        layout.Controls.Add(list, 0, 3);
        layout.Controls.Add(status, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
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
            if (selectedOnly.Checked && IsHandleCreated)
                BeginInvoke(() => { if (!IsDisposed) RebuildList(); });
        };
        selectedOnly.CheckedChanged += (_, _) => RebuildList();
        clearSelection.Click += (_, _) =>
        {
            selected.Clear();
            RebuildList();
        };
        search.TextChanged += (_, _) => RebuildList();
        Shown += async (_, _) =>
        {
            ResizeColumns();
            await LoadAppsAsync();
        };
        RebuildList();
    }

    private void BrowseForExecutable()
    {
        using var dialog = new OpenFileDialog
        {
            Title = L.T("Select a program executable"),
            Filter = L.T("Programs (*.exe)|*.exe"),
            CheckFileExists = true,
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        foreach (var file in dialog.FileNames)
        {
            var fullPath = Path.GetFullPath(file);
            var description = "";
            try { description = FileVersionInfo.GetVersionInfo(fullPath).FileDescription?.Trim() ?? ""; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            var name = description.Length > 0 ? description : Path.GetFileNameWithoutExtension(fullPath);
            AddCustomTarget(AppTarget.Executable(name, fullPath));
        }
    }

    private void BrowseForFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = L.T("Select an application folder"),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))
            return;
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dialog.SelectedPath));
        var name = Path.GetFileName(fullPath);
        if (string.IsNullOrWhiteSpace(name))
            name = fullPath;
        AddCustomTarget(AppTarget.Directory(name, "Folder", fullPath));
    }

    private void AddCustomTarget(AppTarget target)
    {
        selected[target.Pattern] = target;
        catalog = catalog.Concat([target]).DistinctBy(app => app.Pattern, StringComparer.OrdinalIgnoreCase)
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        RebuildList();
    }

    private void ResizeColumns() =>
        list.Columns[0].Width = Math.Max(100,
            list.ClientSize.Width - list.Columns[1].Width - SystemInformation.VerticalScrollBarWidth - 4);

    private async Task LoadAppsAsync()
    {
        AppTarget[] found;
        try { found = await discover(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
        {
            if (!IsDisposed)
                status.Text = L.T("Could not scan for apps. Close Apps and try again.");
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
            foreach (var app in (loaded ? catalog : selected.Values.AsEnumerable())
                .Where(app => !selectedOnly.Checked || selected.ContainsKey(app.Pattern))
                .Where(app => app.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || app.Kind.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || L.T(app.Kind).Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            {
                var row = new ListViewItem([app.Name, L.T(app.Kind)]) { Tag = app };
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
        clearSelection.Enabled = selected.Count > 0;
        status.Text = loaded ? L.F("{0} selected · {1} shown", L.Number(selected.Count), L.Number(list.Items.Count))
            : L.T("Finding installed apps and games…");
    }
}
