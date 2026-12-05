namespace LinkTunnel;

internal sealed class WarpDialog : Form
{
    private readonly TextBox config = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Consolas", 9.5f), RightToLeft = RightToLeft.No
    };
    private readonly Label status = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button register = new() { Text = L.T("Register automatically") };
    private readonly Button refresh = new() { Text = L.T("Find working WARP IP") };
    private readonly Button remove = new() { Text = L.T("Remove") };
    private readonly Button save = new() { Text = L.T("Save") };
    private readonly Button cancel = new() { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel };
    private readonly Func<CancellationToken, Task<WarpProfile>>? registerWarp;
    private readonly Func<Action<string>, CancellationToken, Task<WarpProfile?>>? refreshWarpIp;
    private readonly string[]? preservedCustomDomains;
    private CancellationTokenSource? operation;
    private bool closeAfterCancellation;
    public WarpProfile? Profile { get; private set; }
    public bool Removed { get; private set; }
    public bool SavedDirectly { get; private set; }

    public WarpDialog(WarpProfile? existing, Func<CancellationToken, Task<WarpProfile>>? registerWarp,
        Func<Action<string>, CancellationToken, Task<WarpProfile?>>? refreshWarpIp = null)
    {
        this.registerWarp = registerWarp;
        this.refreshWarpIp = refreshWarpIp;
        preservedCustomDomains = existing?.CustomDomains;
        Profile = existing;
        Text = L.T("WARP configuration");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        MinimumSize = new Size(560, 440);
        ClientSize = new Size(600, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        L.Apply(this);
        DashboardTheme.StyleWindow(this);
        DashboardTheme.StyleInput(config);
        DashboardTheme.StyleButton(register, primary: existing is null);
        DashboardTheme.StyleButton(refresh);
        DashboardTheme.StyleButton(remove);
        DashboardTheme.StyleButton(save, primary: existing is not null);
        DashboardTheme.StyleButton(cancel, subtle: true);
        if (existing is not null)
        {
            config.Text = existing.ToWgcf();
            register.Text = L.T("Re-register WARP");
        }
        status.MaximumSize = new Size(560, 0);

        var note = DashboardTheme.Label(
            L.T("Paste a WireGuard WARP configuration (wgcf-profile.conf) or register a new WARP profile through your active VPN."),
            9, color: DashboardTheme.Muted);
        note.MaximumSize = new Size(560, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
            BackColor = DashboardTheme.Background, Margin = new Padding(0, 4, 0, 2)
        };
        actions.Controls.AddRange([register, refresh]);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = DashboardTheme.Background, Margin = new Padding(0, 6, 0, 0)
        };
        footer.Controls.AddRange([cancel, save, remove]);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5,
            Padding = new Padding(18, 16, 18, 14), BackColor = DashboardTheme.Background
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(note, 0, 0);
        layout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(config, 0, 2);
        layout.Controls.Add(status, 0, 3);
        layout.Controls.Add(footer, 0, 4);
        Controls.Add(layout);

        CancelButton = cancel;
        UpdateState();
        register.Click += async (_, _) => await RegisterAsync();
        refresh.Click += async (_, _) => await RefreshIpAsync();
        remove.Click += (_, _) =>
        {
            Profile = null;
            Removed = true;
            DialogResult = DialogResult.OK;
        };
        save.Click += (_, _) => Save();
        FormClosing += (_, e) =>
        {
            if (operation is not { } current)
                return;
            if (e.CloseReason is CloseReason.UserClosing or CloseReason.None)
            {
                e.Cancel = true;
                closeAfterCancellation = true;
                status.Text = L.T("Cancelling…");
            }
            current.Cancel();
        };
    }

    private void UpdateState()
    {
        var busy = operation is not null;
        config.Enabled = !busy;
        register.Enabled = !busy && registerWarp is not null;
        refresh.Enabled = !busy && refreshWarpIp is not null && Profile is not null;
        remove.Enabled = !busy && Profile is not null;
        save.Enabled = !busy;
        if (!busy && registerWarp is null)
            status.Text = L.T("Connect to your VPN first to register or rotate WARP automatically, or paste a config above.");
    }

    private async Task RegisterAsync()
    {
        if (registerWarp is null)
            return;
        var prompt = Profile is null
            ? L.T("Registering WARP creates a free Cloudflare WARP profile via Cloudflare's API and agrees to Cloudflare's Terms of Service. Continue?")
            : L.T("Replace the current WARP profile with a newly registered Cloudflare WARP device? This agrees to Cloudflare's Terms of Service. Continue?");
        if (L.Message(this, prompt, L.T("Register WARP"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        using var request = new CancellationTokenSource();
        operation = request;
        status.ForeColor = DashboardTheme.Muted;
        status.Text = L.T("Registering WARP through your VPN…");
        UpdateState();
        try
        {
            var registered = await registerWarp(request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (preservedCustomDomains is { Length: > 0 })
                registered = registered with { CustomDomains = preservedCustomDomains };
            Profile = registered;
            config.Text = registered.ToWgcf();
            register.Text = L.T("Re-register WARP");
            status.ForeColor = DashboardTheme.Active;
            status.Text = L.T("WARP registered. Click Save to apply it.");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            status.ForeColor = DashboardTheme.Error;
            status.Text = error.Message;
        }
        finally
        {
            CompleteOperation();
        }
    }

    private async Task RefreshIpAsync()
    {
        if (refreshWarpIp is null)
            return;
        using var request = new CancellationTokenSource();
        operation = request;
        status.ForeColor = DashboardTheme.Muted;
        status.Text = L.T("Checking WARP exit IP…");
        UpdateState();
        try
        {
            var updated = await refreshWarpIp(message =>
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    try { BeginInvoke(() => { if (!IsDisposed && operation == request && !request.IsCancellationRequested) status.Text = message; }); }
                    catch (InvalidOperationException) { }
                }
            }, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (updated is not null)
            {
                Profile = updated;
                SavedDirectly = true;
                config.Text = updated.ToWgcf();
                status.ForeColor = DashboardTheme.Active;
            }
            else
            {
                status.ForeColor = DashboardTheme.Error;
            }
        }
        catch (OperationCanceledException)
        {
            status.ForeColor = DashboardTheme.Muted;
            status.Text = L.T("WARP IP search cancelled.");
        }
        catch (Exception error)
        {
            status.ForeColor = DashboardTheme.Error;
            status.Text = error.Message;
        }
        finally
        {
            CompleteOperation();
        }
    }

    private void CompleteOperation()
    {
        operation = null;
        if (IsDisposed)
            return;
        if (closeAfterCancellation)
            DialogResult = DialogResult.Cancel;
        else
            UpdateState();
    }

    private void Save()
    {
        if (SavedDirectly && Profile is { } saved && config.Text == saved.ToWgcf())
        {
            DialogResult = DialogResult.OK;
            return;
        }
        try
        {
            var parsed = WarpProfile.Parse(config.Text);
            if (preservedCustomDomains is { Length: > 0 })
                parsed = parsed with { CustomDomains = preservedCustomDomains };
            Profile = parsed;
            Removed = false;
            DialogResult = DialogResult.OK;
        }
        catch (FormatException error)
        {
            status.ForeColor = DashboardTheme.Error;
            status.Text = error.Message;
        }
    }
}
