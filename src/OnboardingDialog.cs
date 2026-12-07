namespace LinkTunnel;

internal sealed class OnboardingDialog : Form
{
    public OnboardingDialog()
    {
        Text = L.T("Welcome to Hummingbird");
        ClientSize = new(610, 430);
        MinimumSize = new(520, 380);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);

        var later = new Button
        {
            Text = L.T("Set up later"),
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };
        var add = new Button
        {
            Text = L.T("Add profile"),
            AutoSize = true,
            DialogResult = DialogResult.OK
        };
        DashboardTheme.StyleButton(later);
        DashboardTheme.StyleButton(add, primary: true);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new(0, 10, 0, 0)
        };
        actions.Controls.AddRange([add, later]);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new(24)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));

        var heading = DashboardTheme.Label(L.T("Let's get your first connection ready"), 18, true);
        heading.Margin = new(0, 0, 0, 14);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(Step("1", L.T("Add the VLESS or VMess link given to you by your service provider.")), 0, 1);
        layout.Controls.Add(Step("2", L.T("Select your profile and click Connect. Approve the Windows administrator prompt only after verifying where you downloaded Hummingbird.")), 0, 2);
        layout.Controls.Add(Step("3", L.T("Only enable WARP or Proton if your provider's instructions say to use it for AI sites.")), 0, 3);
        layout.Controls.Add(Step("4", L.T("Run the latency test. If it fails, open Engine logs and copy the error report to your provider.")), 0, 4);
        layout.Controls.Add(actions, 0, 5);
        Controls.Add(layout);

        AcceptButton = add;
        CancelButton = later;
    }

    private static Control Step(string number, string description)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new(0, 5, 0, 5)
        };
        row.ColumnStyles.Add(new(SizeType.Absolute, 38));
        row.ColumnStyles.Add(new(SizeType.Percent, 100));
        var badge = DashboardTheme.Label(number, 13, true, DashboardTheme.Active);
        badge.AutoSize = false;
        badge.Size = new(28, 28);
        badge.TextAlign = ContentAlignment.MiddleCenter;
        var text = DashboardTheme.Label(description, 10, color: DashboardTheme.Muted);
        text.MaximumSize = new(500, 0);
        row.Controls.Add(badge, 0, 0);
        row.Controls.Add(text, 1, 0);
        return row;
    }
}

internal static class OnboardingState
{
    public static string Path =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LinkTunnel",
            "onboarding.txt");

    public static bool ShouldShow(int profileCount) => ShouldShow(profileCount, Path);

    internal static bool ShouldShow(int profileCount, string statePath)
    {
        if (profileCount > 0)
            return false;
        try { return !File.Exists(statePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void MarkSeen()
    {
        var directory = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path, "1");
    }
}
