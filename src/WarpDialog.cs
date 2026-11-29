using System.Text.Json;

namespace LinkTunnel;

internal sealed class WarpDialog : Form
{
    public WarpProfile? Result { get; private set; }
    public bool Removed { get; private set; }
    private CancellationTokenSource? refreshCancellation;

    public WarpDialog(
        WarpProfile? existing,
        Func<CancellationToken, Task<WarpProfile>>? registerWarp = null,
        Func<CancellationToken, Task<string>>? getWarpIp = null,
        Func<CancellationToken, IProgress<string>, Task<string>>? refreshWarp = null)
    {
        Text = L.T("WARP setup");
        ClientSize = new Size(650, 500);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;

        var profile = new TextBox
        {
            AccessibleName = L.T("WARP profile"), Dock = DockStyle.Fill, Multiline = true,
            AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, WordWrap = false,
            Font = new Font("Consolas", 9.5f), RightToLeft = RightToLeft.No,
            Text = existing?.ToWgcf() ?? ""
        };
        DashboardTheme.StyleInput(profile);
        var error = new Label { AutoSize = true, ForeColor = DashboardTheme.Error, MaximumSize = new Size(590, 0) };
        var warpIp = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
        var refreshStatus = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
        warpIp.MaximumSize = new Size(590, 0);
        refreshStatus.MaximumSize = new Size(590, 0);
        var save = new Button { Text = L.T("Save WARP"), AutoSize = true };
        var refresh = new Button
        {
            Text = L.T("Find working WARP IP"), AutoSize = true,
            Enabled = existing is not null && getWarpIp is not null && refreshWarp is not null
        };
        var register = new Button
        {
            Text = L.T("Register automatically"), AutoSize = true,
            Enabled = existing is null && registerWarp is not null
        };
        var remove = new Button { Text = L.T("Remove"), AutoSize = true, Enabled = existing is not null };
        var cancel = new Button { Text = L.T("Cancel"), AutoSize = true };
        DashboardTheme.StyleButton(refresh);
        DashboardTheme.StyleButton(register, primary: true);
        DashboardTheme.StyleButton(save);
        DashboardTheme.StyleButton(remove);
        DashboardTheme.StyleButton(cancel);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([refresh, register, save, remove, cancel]);
        var form = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, RowCount = 7,
            Padding = new Padding(18, 12, 18, 12)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var heading = DashboardTheme.Label(Text, 17, true);
        form.Controls.Add(heading, 0, 0);
        form.Controls.Add(DashboardTheme.Label(registerWarp is null
            ? L.T("Connect to your VPN first, then register automatically. You can also import a wgcf profile below.")
            : L.T("Register automatically through the active VPN, or paste a wgcf profile below."), 9,
            color: DashboardTheme.Muted), 0, 1);
        var input = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Height = 250 };
        input.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        input.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        input.Controls.Add(profile, 0, 0);
        form.Controls.Add(input, 0, 2);
        form.Controls.Add(warpIp, 0, 3);
        form.Controls.Add(error, 0, 4);
        form.Controls.Add(refreshStatus, 0, 5);
        form.Controls.Add(actions, 0, 6);
        Controls.Add(form);

        AcceptButton = save;
        CancelButton = cancel;
        ActiveControl = profile;
        Shown += async (_, _) =>
        {
            if (getWarpIp is null)
                return;
            warpIp.Text = L.T("Checking WARP IP…");
            try
            {
                var ip = await getWarpIp(CancellationToken.None);
                if (!IsDisposed)
                    warpIp.Text = L.F("Current WARP IP: {0}", L.Ltr(ip));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or OperationCanceledException
                or InvalidOperationException or IOException)
            {
                if (!IsDisposed)
                    warpIp.Text = L.T("WARP IP unavailable");
            }
            finally
            {
                if (!IsDisposed)
                    refresh.Enabled = existing is not null && refreshWarp is not null;
            }
        };
        FormClosing += (_, e) =>
        {
            if (refreshCancellation is not { IsCancellationRequested: false })
                return;
            e.Cancel = true;
            refreshCancellation.Cancel();
        };
        cancel.Click += (_, _) =>
        {
            if (refreshCancellation is { IsCancellationRequested: false })
            {
                refreshCancellation.Cancel();
                cancel.Enabled = false;
                return;
            }
            DialogResult = DialogResult.Cancel;
        };
        register.Click += async (_, _) =>
        {
            if (registerWarp is null)
                return;
            if (L.Message(this,
                L.T("Hummingbird will create a free Cloudflare WARP device registration. Do you agree to Cloudflare's Terms of Service? https://www.cloudflare.com/application/terms/"),
                L.T("WARP registration"), MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            register.Enabled = save.Enabled = remove.Enabled = refresh.Enabled = cancel.Enabled = false;
            profile.ReadOnly = true;
            UseWaitCursor = true;
            error.ForeColor = DashboardTheme.Muted;
            error.Text = L.T("Registering WARP…");
            try
            {
                var registered = await registerWarp(CancellationToken.None);
                profile.Text = registered.ToWgcf();
                Result = registered;
                DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException
                or IOException or OperationCanceledException or KeyNotFoundException or System.ComponentModel.Win32Exception)
            {
                error.ForeColor = DashboardTheme.Error;
                error.Text = e switch
                {
                    OperationCanceledException => L.T("WARP registration timed out."),
                    HttpRequestException => L.T("Could not reach Cloudflare to register WARP."),
                    JsonException or KeyNotFoundException => L.T("Cloudflare returned an unexpected WARP registration response."),
                    _ => e.Message
                };
            }
            finally
            {
                UseWaitCursor = false;
                profile.ReadOnly = false;
                register.Enabled = existing is null && registerWarp is not null;
                refresh.Enabled = existing is not null && refreshWarp is not null;
                save.Enabled = cancel.Enabled = true;
                remove.Enabled = existing is not null;
            }
        };
        refresh.Click += async (_, _) =>
        {
            if (refreshWarp is null)
                return;
            refreshCancellation = new CancellationTokenSource();
            var progress = new Progress<string>(message =>
            {
                if (IsDisposed)
                    return;
                refreshStatus.Text = message;
                refreshStatus.ForeColor = DashboardTheme.Muted;
            });
            refresh.Enabled = register.Enabled = save.Enabled = remove.Enabled = false;
            profile.ReadOnly = true;
            UseWaitCursor = true;
            error.ForeColor = DashboardTheme.Muted;
            error.Text = L.T("Finding a working WARP exit…");
            refreshStatus.Text = L.T("Finding a working WARP exit…");
            try
            {
                var ip = await refreshWarp(refreshCancellation.Token, progress);
                if (!IsDisposed)
                {
                    warpIp.Text = L.F("Current WARP IP: {0}", L.Ltr(ip));
                    error.ForeColor = DashboardTheme.Active;
                    error.Text = L.T("Gemini is reachable through WARP.");
                    refreshStatus.Text = "";
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    error.ForeColor = DashboardTheme.Muted;
                    error.Text = L.T("WARP exit search cancelled.");
                    refreshStatus.Text = "";
                }
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException
                or IOException or System.ComponentModel.Win32Exception)
            {
                if (!IsDisposed)
                {
                    error.ForeColor = DashboardTheme.Error;
                    error.Text = e.Message;
                }
            }
            finally
            {
                refreshCancellation.Dispose();
                refreshCancellation = null;
                if (!IsDisposed)
                {
                    UseWaitCursor = false;
                    profile.ReadOnly = false;
                    refresh.Enabled = existing is not null && refreshWarp is not null;
                    register.Enabled = existing is null && registerWarp is not null;
                    save.Enabled = cancel.Enabled = true;
                    remove.Enabled = existing is not null;
                }
            }
        };
        save.Click += (_, _) =>
        {
            try
            {
                Result = WarpProfile.Parse(profile.Text);
                DialogResult = DialogResult.OK;
            }
            catch (FormatException e) { error.Text = e.Message; }
        };
        remove.Click += (_, _) =>
        {
            Removed = true;
            DialogResult = DialogResult.OK;
        };
    }
}
