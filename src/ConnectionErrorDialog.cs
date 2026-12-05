using System.Runtime.InteropServices;

namespace LinkTunnel;

internal sealed class ConnectionErrorDialog : Form
{
    public ConnectionErrorDialog(string heading, string message)
    {
        Text = heading;
        ClientSize = new(620, 310);
        MinimumSize = new(480, 250);
        Font = new("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        DashboardTheme.StyleWindow(this);
        L.Apply(this);

        var details = new TextBox
        {
            Text = message, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, WordWrap = true, Dock = DockStyle.Fill,
            AccessibleName = L.T("Error details")
        };
        var copy = new Button { Text = L.T("Copy"), AutoSize = true };
        var close = new Button { Text = L.T("Close"), AutoSize = true, DialogResult = DialogResult.OK };
        DashboardTheme.StyleButton(copy);
        DashboardTheme.StyleButton(close, primary: true);
        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(message);
                copy.Text = L.T("Copied");
            }
            catch (ExternalException) { }
        };
        var actions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            Margin = new(0, 12, 0, 0)
        };
        actions.Controls.AddRange([close, copy]);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            Padding = new(20)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        var title = DashboardTheme.Label(heading, 17, true, DashboardTheme.Error);
        title.Margin = new(0, 0, 0, 12);
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(DashboardTheme.InputFrame(details), 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);
        AcceptButton = close;
        CancelButton = close;
        ActiveControl = close;
    }
}
