using System.Diagnostics;

namespace LinkTunnel;

internal sealed class UpdateDialog : Form
{
    private readonly UpdateRelease release;
    private readonly bool tunnelActive;
    private readonly Func<DownloadedUpdate, Task> installUpdate;
    private readonly TextBox notes = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        AccessibleName = L.T("Release notes")
    };
    private readonly Label status = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button view = new() { Text = L.T("View release"), AutoSize = true };
    private readonly Button download = new() { Text = L.T("Update now"), AutoSize = true };
    private readonly Button close = new() { Text = L.T("Later"), AutoSize = true, DialogResult = DialogResult.Cancel };
    private CancellationTokenSource? downloadOperation;

    public UpdateDialog(UpdateRelease release, bool tunnelActive, Func<DownloadedUpdate, Task> installUpdate)
    {
        this.release = release;
        this.tunnelActive = tunnelActive;
        this.installUpdate = installUpdate;
        Text = L.T("Update available");
        ClientSize = new(650, 470);
        MinimumSize = new(520, 380);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        DashboardTheme.StyleInput(notes);
        DashboardTheme.StyleButton(view);
        DashboardTheme.StyleButton(download, primary: true);
        DashboardTheme.StyleButton(close);

        notes.Text = string.IsNullOrWhiteSpace(release.Notes)
            ? L.T("No release notes were provided.")
            : release.Notes.Replace("\r\n", Environment.NewLine);
        status.Text = L.T("The update will be verified against the official GitHub SHA-256 file, installed, and relaunched. Hummingbird remains unsigned.");
        status.MaximumSize = new(590, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };
        actions.Controls.AddRange([download, view, close]);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new(20)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        var heading = DashboardTheme.Label(
            L.F("Hummingbird {0} is available", L.Ltr(release.Tag.TrimStart('v'))), 18, true);
        heading.Margin = new(0, 0, 0, 8);
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(DashboardTheme.Label(
            L.F("Installed version: {0}", UpdateService.CurrentVersion.ToString(3)), 9,
            color: DashboardTheme.Muted), 0, 1);
        layout.Controls.Add(DashboardTheme.InputFrame(notes), 0, 2);
        layout.Controls.Add(status, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);

        view.Click += (_, _) => OpenWithShell(release.Page);
        download.Click += async (_, _) => await DownloadAsync();
        FormClosing += (_, _) => downloadOperation?.Cancel();
        AcceptButton = download;
        CancelButton = close;
    }

    private async Task DownloadAsync()
    {
        if (downloadOperation is not null)
            return;
        using var operation = new CancellationTokenSource();
        downloadOperation = operation;
        download.Enabled = view.Enabled = close.Enabled = false;
        status.ForeColor = DashboardTheme.Muted;
        status.Text = L.T("Downloading and verifying the update…");
        try
        {
            var progress = new Progress<long>(bytes =>
            {
                if (!IsDisposed)
                    status.Text = L.F("Downloaded {0:0.0} MB of {1:0.0} MB…",
                        bytes / 1024d / 1024d, release.ArchiveSize / 1024d / 1024d);
            });
            var update = await UpdateService.DownloadAsync(release, operation.Token, progress);
            if (IsDisposed)
                return;
            if (tunnelActive && L.Message(this,
                    L.T("Installing the update will disconnect the active tunnel and restart Hummingbird. Continue?"),
                    L.T("Install update"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                status.Text = L.T("Checksum verified. The update is saved in Downloads; it was not installed.");
                download.Text = L.T("Update now");
                return;
            }
            status.ForeColor = DashboardTheme.Active;
            status.Text = L.T("Checksum verified. Installing and restarting Hummingbird…");
            await installUpdate(update);
        }
        catch (OperationCanceledException)
        {
            status.Text = L.T("Update download cancelled.");
        }
        catch (Exception error)
        {
            status.ForeColor = DashboardTheme.Error;
            status.Text = error.Message;
        }
        finally
        {
            downloadOperation = null;
            if (!IsDisposed)
                view.Enabled = close.Enabled = download.Enabled = true;
        }
    }

    private static void OpenWithShell(Uri uri) =>
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
}
