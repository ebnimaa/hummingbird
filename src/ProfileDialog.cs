namespace LinkTunnel;

internal sealed class ProfileDialog : Form
{
    public ProfileDialog(Action<string, string> save, SavedProfile? existing = null)
    {
        Text = existing is null ? L.T("Add profile") : L.T("Edit profile");
        ClientSize = new Size(560, 253);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowOnly;
        Font = new Font("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;

        var link = new TextBox
        {
            AccessibleName = L.T("VLESS or VMess share link"), Dock = DockStyle.Fill,
            MaxLength = 32768, UseSystemPasswordChar = true, RightToLeft = RightToLeft.No
        };
        var name = new TextBox
        {
            AccessibleName = L.T("Name (optional)"), Dock = DockStyle.Fill,
            MaxLength = 80, PlaceholderText = L.T("Uses the name from the link if left blank"),
            Text = existing?.Name ?? ""
        };
        var reveal = new CheckBox { Text = L.T("Show"), AutoSize = true, MinimumSize = new Size(53, 0), Anchor = AnchorStyles.Left };
        DashboardTheme.StyleCheckBox(reveal);
        reveal.CheckedChanged += (_, _) => link.UseSystemPasswordChar = !reveal.Checked;
        var error = new Label { AutoSize = true, ForeColor = DashboardTheme.Error, MaximumSize = new Size(505, 0) };
        var add = new Button { Text = L.T("Save profile"), AutoSize = true };
        var cancel = new Button { Text = L.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        DashboardTheme.StyleButton(add, primary: true);
        DashboardTheme.StyleButton(cancel);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([add, cancel]);
        var form = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2, RowCount = 7,
            Padding = new Padding(18, 12, 18, 12)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = DashboardTheme.Label(Text, 17, true);
        form.Controls.Add(heading, 0, 0);
        form.SetColumnSpan(heading, 2);
        form.Controls.Add(DashboardTheme.Label(existing is null
            ? L.T("VLESS or VMess share link")
            : L.T("Replacement link (leave blank to keep current)")), 0, 1);
        form.Controls.Add(DashboardTheme.InputFrame(link), 0, 2);
        form.Controls.Add(reveal, 1, 2);
        var nameLabel = DashboardTheme.Label(L.T("Name (optional)"));
        nameLabel.Margin = new Padding(0, 8, 0, 2);
        form.Controls.Add(nameLabel, 0, 3);
        var nameFrame = DashboardTheme.InputFrame(name);
        form.Controls.Add(nameFrame, 0, 4);
        form.SetColumnSpan(nameFrame, 2);
        form.Controls.Add(error, 0, 5);
        form.SetColumnSpan(error, 2);
        form.Controls.Add(actions, 0, 6);
        form.SetColumnSpan(actions, 2);
        Controls.Add(form);

        AcceptButton = add;
        CancelButton = cancel;
        ActiveControl = existing is null ? link : name;
        add.Click += (_, _) =>
        {
            try
            {
                save(link.Text.Trim(), name.Text.Trim());
                DialogResult = DialogResult.OK;
            }
            catch (FormatException e) { error.Text = e.Message; }
            catch (Exception e) when (ProfileStore.IsStorageError(e))
            {
                error.Text = L.T("Could not save to Windows profile storage. Check access to the profile storage folder.");
            }
        };
    }
}
