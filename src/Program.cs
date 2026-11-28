namespace LinkTunnel;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\LinkTunnel-Windows", out var first);
        if (!first)
        {
            if (EventWaitHandle.TryOpenExisting(@"Local\LinkTunnel-ShowWindow", out var running))
            {
                using (running) running.Set();
            }
            else
                MessageBox.Show("A VPN window is already running. Close the earlier build before opening Hummingbird.", DashboardTheme.AppName);
            return;
        }
        using var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LinkTunnel-ShowWindow");
        using var window = new MainWindow();
        _ = window.Handle;
        var registration = ThreadPool.RegisterWaitForSingleObject(showWindow, (_, _) =>
        {
            try { window.BeginInvoke(window.OpenWindow); }
            catch (InvalidOperationException) { }
        }, null, Timeout.Infinite, executeOnlyOnce: false);
        try { Application.Run(window); }
        finally { registration.Unregister(null); }
    }
}

internal sealed partial class MainWindow : Form
{
    private readonly ComboBox profiles = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill,
        DisplayMember = nameof(SavedProfile.Name) };
    private readonly Button addProfile = new() { Text = "Add profile…", AutoSize = true };
    private readonly Button removeProfile = new() { Text = "Remove profile", AutoSize = true };
    private readonly Label profileLabel = DashboardTheme.Label("Saved profiles", 12, true);
    private readonly ComboBox mode = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ListBox apps = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly Button connect = new() { Text = "Connect", AutoSize = true };
    private readonly Button test = new() { Text = "Start test", AutoSize = true, Enabled = false };
    private readonly Button chooseApps = new() { Text = "Apps", AutoSize = true };
    private readonly Label status = DashboardTheme.Label("Disconnected", 10, true);
    private readonly Label latency = DashboardTheme.Label("— ms", 19, true);
    private readonly Label samples = DashboardTheme.Label("No samples", 9, color: DashboardTheme.Muted);
    private readonly Label splitInfo = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly CheckBox lowLatency = new() { Text = "Low latency (VLESS REALITY)", AutoSize = true };
    private readonly System.Windows.Forms.Timer monitor = new() { Interval = 1000 };
    private readonly TrafficMonitor traffic = new();
    private readonly TrafficGraph graph = new();
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem trayOpen = new("Open " + DashboardTheme.AppName);
    private readonly ToolStripMenuItem trayConnect = new("Connect");
    private readonly ToolStripMenuItem trayDisconnect = new("Disconnect");
    private readonly ToolStripMenuItem trayExit = new("Exit");
    private readonly Icon trayIcon = DashboardTheme.LoadIcon(16);
    private readonly Icon windowIcon = DashboardTheme.LoadIcon(48);
    private CancellationTokenSource? probe;
    private ITunnelSession? tunnel;
    private Task? connectionOperation;
    private readonly Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, Task<ITunnelSession>> connectTunnel;
    private readonly ProfileStore profileStore;
    private SavedProfiles savedProfiles = SavedProfiles.Empty;
    private bool profilesAvailable;
    private bool busy;
    private bool exitRequested;
    private bool allowClose;
    private bool loadingTraffic;
    private bool showedTrayHint;
    private bool dialogOpen;
    private bool restoringProfile;

    public MainWindow() : this(new ProfileStore()) { }

    internal MainWindow(ProfileStore profileStore,
        Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, Task<ITunnelSession>>? connectTunnel = null,
        bool showTray = true)
    {
        this.profileStore = profileStore;
        this.connectTunnel = connectTunnel ?? (async (profile, split, choices, fast) =>
            await Tunnel.ConnectAsync(profile, split, choices, fast));
        Text = DashboardTheme.AppName;
        ClientSize = new Size(966, 660);
        MinimumSize = new Size(810, 610);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        DashboardTheme.StyleWindow(this);
        Font = new Font("Segoe UI", 10);
        Icon = windowIcon;

        mode.Items.AddRange(["Tunnel all apps", "Only tunnel selected apps", "Bypass selected apps"]);
        mode.SelectedIndex = 0;
        profiles.AccessibleName = "Saved profiles";
        apps.AccessibleName = "Selected apps and games";
        mode.AccessibleName = "Split tunnel mode";
        status.Text = connectTunnel is not null || File.Exists(Tunnel.EnginePath) ? "Disconnected" : "Engine setup required";
        BuildDashboard();
        SetupTray(showTray);

        mode.SelectedIndexChanged += (_, _) => SaveProfileSettings();
        lowLatency.CheckedChanged += (_, _) => SaveProfileSettings();
        addProfile.Click += (_, _) => { using var dialog = new ProfileDialog(AddSavedProfile); ShowSettingsDialog(dialog); };
        removeProfile.Click += (_, _) => RemoveSavedProfile();
        profiles.SelectedIndexChanged += (_, _) =>
        {
            if (!restoringProfile && profiles.SelectedItem is SavedProfile selected && selected.Id != savedProfiles.SelectedId)
                TryCommitProfiles(savedProfiles with { SelectedId = selected.Id }, replaceItems: false);
        };
        chooseApps.Click += (_, _) => ChooseApps();
        connect.Click += async (_, _) => await ChangeConnectionAsync();
        test.Click += async (_, _) => await ToggleProbeAsync();
        monitor.Tick += async (_, _) => await MonitorTunnelAsync();
        FormClosing += OnClosing;
        try
        {
            savedProfiles = profileStore.Load();
            profilesAvailable = true;
        }
        catch (Exception e) when (ProfileStore.IsStorageError(e)) { }
        ShowSavedProfiles();
        RefreshControls();
        monitor.Start();
    }

    private void RefreshControls()
    {
        var ready = !busy && !exitRequested && !dialogOpen;
        var editable = ready && tunnel is null;
        var hasProfile = profiles.SelectedItem is SavedProfile;
        var split = mode.SelectedIndex != (int)SplitMode.All;
        mode.Enabled = editable && hasProfile;
        profiles.Enabled = editable && profilesAvailable && profiles.Items.Count > 0;
        addProfile.Enabled = editable && profilesAvailable;
        removeProfile.Enabled = profiles.Enabled && profiles.SelectedItem is SavedProfile;
        lowLatency.Enabled = editable && hasProfile;
        chooseApps.Enabled = editable && hasProfile;
        appCount.Text = $"{apps.Items.Count} selected";
        connect.Enabled = ready && (tunnel is not null || profiles.SelectedItem is SavedProfile);
        connect.Text = tunnel is null ? "Connect" : "Disconnect";
        test.Enabled = ready && tunnel is not null;
        test.Text = probe is null ? "Start test" : "Stop test";
        splitInfo.Text = split ? "Windows DNS uses the tunnel in both split modes."
            : "All apps use the tunnel.";
        status.BackColor = tunnel is null ? DashboardTheme.Input : DashboardTheme.ActiveBackground;
        status.ForeColor = tunnel is null ? DashboardTheme.Muted : DashboardTheme.Active;
        tray.Text = DashboardTheme.AppName + " · " + (exitRequested ? "Exiting…" : status.Text);
        trayOpen.Enabled = !exitRequested && !dialogOpen;
        trayConnect.Enabled = connect.Enabled && tunnel is null;
        trayDisconnect.Enabled = connect.Enabled && tunnel is not null;
        trayExit.Enabled = !exitRequested && !dialogOpen;
    }

    private void ShowSavedProfiles(bool replaceItems = true)
    {
        restoringProfile = true;
        try
        {
            if (replaceItems)
            {
                profiles.Items.Clear();
                profiles.Items.AddRange(savedProfiles.Profiles);
                profiles.SelectedIndex = Array.FindIndex(savedProfiles.Profiles, profile => profile.Id == savedProfiles.SelectedId);
                if (profiles.SelectedIndex < 0 && profiles.Items.Count > 0)
                    profiles.SelectedIndex = 0;
            }
            var selected = profiles.SelectedItem is SavedProfile entry
                ? Array.Find(savedProfiles.Profiles, profile => profile.Id == entry.Id) : null;
            mode.SelectedIndex = (int)(selected?.Mode ?? SplitMode.All);
            lowLatency.Checked = selected?.LowLatency ?? false;
            apps.Items.Clear();
            apps.Items.AddRange(selected?.SelectedApps ?? []);
        }
        finally { restoringProfile = false; }
        profileLabel.Text = profilesAvailable
            ? (profiles.Items.Count > 0 ? "Saved profiles" : "No saved profiles")
            : "Saved profiles unavailable";
        RefreshControls();
    }

    private void CommitProfiles(SavedProfiles next, bool replaceItems = true)
    {
        profileStore.Save(next);
        savedProfiles = next;
        ShowSavedProfiles(replaceItems);
    }

    private void TryCommitProfiles(SavedProfiles next, bool replaceItems = true)
    {
        try { CommitProfiles(next, replaceItems); }
        catch (Exception e) when (ProfileStore.IsStorageError(e))
        {
            ShowSavedProfiles();
            MessageBox.Show(this, "Could not update the saved profiles. Check access to the profile storage folder.",
                "Saved profiles", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void AddSavedProfile(string shareLink, string name)
    {
        var existing = Array.Find(savedProfiles.Profiles, profile => profile.Link == shareLink);
        if (existing is not null)
        {
            CommitProfiles(savedProfiles with { SelectedId = existing.Id });
            return;
        }

        var parsed = Profile.Parse(shareLink, out var suggestedName);
        if (name.Length == 0)
            name = new string(suggestedName.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
        if (name.Length == 0)
            name = $"{((string)parsed["type"]).ToUpperInvariant()} · {parsed["server"]}";
        var baseName = name;
        for (var number = 2; savedProfiles.Profiles.Any(profile => profile.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); number++)
            name = $"{baseName} ({number})";

        var added = new SavedProfile(Guid.NewGuid(), name, shareLink);
        CommitProfiles(new([.. savedProfiles.Profiles, added], added.Id));
    }

    private void RemoveSavedProfile()
    {
        if (profiles.SelectedItem is not SavedProfile selected || MessageBox.Show(this,
            $"Remove “{selected.Name}” from saved profiles?", "Remove profile",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        var remaining = savedProfiles.Profiles.Where(profile => profile.Id != selected.Id).ToArray();
        var selectedId = remaining.Length == 0 ? (Guid?)null : remaining[Math.Min(profiles.SelectedIndex, remaining.Length - 1)].Id;
        TryCommitProfiles(new(remaining, selectedId));
    }

    private void ChooseApps()
    {
        using var chooser = new AppPicker(apps.Items.Cast<AppTarget>());
        if (ShowSettingsDialog(chooser) == DialogResult.OK)
            ApplyAppSelection(chooser.Selection);
    }

    private void ApplyAppSelection(AppTarget[] selection)
    {
        restoringProfile = true;
        try
        {
            apps.Items.Clear();
            apps.Items.AddRange(selection);
            if (apps.Items.Count > 0 && mode.SelectedIndex == (int)SplitMode.All)
                mode.SelectedIndex = (int)SplitMode.Exclude;
        }
        finally { restoringProfile = false; }
        SaveProfileSettings();
    }

    private void SaveProfileSettings()
    {
        if (restoringProfile || profiles.SelectedItem is not SavedProfile selected)
            return;
        var current = savedProfiles.Profiles.Single(profile => profile.Id == selected.Id);
        var replacement = current with
        {
            Mode = (SplitMode)mode.SelectedIndex,
            SelectedApps = apps.Items.Cast<AppTarget>().ToArray(),
            LowLatency = lowLatency.Checked
        };
        var next = savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray(),
            SelectedId = current.Id
        };
        try
        {
            profileStore.Save(next);
            savedProfiles = next;
            RefreshControls();
        }
        catch (Exception e) when (ProfileStore.IsStorageError(e))
        {
            ShowSavedProfiles();
            MessageBox.Show(this, "Could not save the settings for this profile.", "Saved profiles",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private DialogResult ShowSettingsDialog(Form child)
    {
        dialogOpen = true;
        RefreshControls();
        try { return child.ShowDialog(this); }
        finally
        {
            dialogOpen = false;
            RefreshControls();
        }
    }

    private Task ChangeConnectionAsync()
    {
        if (busy || exitRequested || dialogOpen)
            return Task.CompletedTask;
        connectionOperation = ToggleConnectionAsync();
        return connectionOperation;
    }

    private async Task ToggleConnectionAsync()
    {
        if (tunnel is not null)
        {
            await DisconnectAsync("Disconnected");
            return;
        }
        if (profiles.SelectedItem is not SavedProfile selectedProfile)
            return;
        busy = true;
        status.Text = "Starting tunnel…";
        RefreshControls();
        try
        {
            var selected = (SplitMode)mode.SelectedIndex;
            if (selected != SplitMode.All && apps.Items.Count == 0)
                throw new InvalidOperationException("Add at least one app for this split-tunnel mode.");
            tunnel = await connectTunnel(Profile.Parse(selectedProfile.Link), selected, apps.Items.Cast<AppTarget>().ToArray(), lowLatency.Checked);
            status.Text = lowLatency.Checked ? "Low latency active" : "Tunnel active";
            latency.Text = "— ms";
            samples.Text = "No samples";
            traffic.Reset();
            graph.Reset(connected: true);
        }
        catch (Exception e)
        {
            status.Text = "Disconnected";
            ReportConnectionError("Could not connect", e.Message);
        }
        finally
        {
            busy = false;
            RefreshControls();
        }
    }

    private async Task DisconnectAsync(string result)
    {
        busy = true;
        probe?.Cancel();
        status.Text = "Stopping…";
        RefreshControls();
        var active = tunnel;
        tunnel = null;
        traffic.Reset();
        graph.Reset(connected: false);
        try
        {
            if (active is not null)
                await active.DisposeAsync();
            status.Text = result;
        }
        catch (Exception e)
        {
            status.Text = "Disconnect reported an error";
            ReportConnectionError("Could not disconnect", e.Message);
        }
        finally
        {
            busy = false;
            RefreshControls();
        }
    }

    private async Task ToggleProbeAsync()
    {
        if (probe is not null)
        {
            probe.Cancel();
            return;
        }
        if (tunnel is not { } active)
            return;
        using var cancellation = new CancellationTokenSource();
        probe = cancellation;
        RefreshControls();
        var history = new Queue<string>();
        latency.Text = "Testing…";
        samples.Text = "Waiting for the first sample";
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var sample = "Failed";
                var error = "";
                try { sample = $"{await active.ProbeAsync(cancellation.Token):0} ms"; }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
                catch (OperationCanceledException) { sample = "Timeout"; error = "Timed out"; }
                catch (HttpRequestException e) { error = e.InnerException != null &&
                    e.Message == "REALITY verification failed" ? e.Message : "Probe failed"; }
                latency.Text = error.Length > 0 ? error : sample;
                history.Enqueue(sample);
                if (history.Count > 6)
                    history.Dequeue();
                samples.Text = string.Join("  ·  ", history);
                await Task.Delay(1000, cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            probe = null;
            if (tunnel is null)
                latency.Text = "— ms";
            if (!IsDisposed)
                RefreshControls();
        }
    }

    private async Task MonitorTunnelAsync()
    {
        if (exitRequested || busy || tunnel is not { } active)
            return;
        if (!active.Running)
        {
            connectionOperation = DisconnectAsync("Engine stopped");
            await connectionOperation;
            return;
        }
        if (loadingTraffic)
            return;
        loadingTraffic = true;
        try
        {
            var sample = await active.ReadTrafficAsync();
            if (!IsDisposed && ReferenceEquals(active, tunnel) && traffic.Observe(sample) is { } rate)
                graph.Append(sample!.Value.Timestamp, rate);
        }
        finally { loadingTraffic = false; }
    }

    private void SetupTray(bool showTray)
    {
        trayMenu.Items.AddRange([trayOpen, new ToolStripSeparator(), trayConnect, trayDisconnect, new ToolStripSeparator(), trayExit]);
        DashboardTheme.StyleMenu(trayMenu);
        tray.ContextMenuStrip = trayMenu;
        tray.Icon = trayIcon;
        tray.Text = DashboardTheme.AppName;
        tray.Visible = showTray;
        tray.DoubleClick += (_, _) => OpenWindow();
        trayOpen.Click += (_, _) => OpenWindow();
        trayConnect.Click += async (_, _) => await ChangeConnectionAsync();
        trayDisconnect.Click += async (_, _) => await ChangeConnectionAsync();
        trayExit.Click += async (_, _) => await RequestExitAsync();
    }

    internal void OpenWindow()
    {
        if (exitRequested || IsDisposed)
            return;
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        Hide();
        if (!showedTrayHint && tray.Visible)
        {
            showedTrayHint = true;
            tray.ShowBalloonTip(2500, "Hummingbird is in the tray", "Right-click its icon for connection controls and Exit.", ToolTipIcon.Info);
        }
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose || e.CloseReason != CloseReason.UserClosing)
            return;
        e.Cancel = true;
        HideToTray();
    }

    private async Task RequestExitAsync()
    {
        if (exitRequested || dialogOpen)
            return;
        exitRequested = true;
        RefreshControls();
        if (connectionOperation is { } pending)
            await pending;
        if (tunnel is not null)
            await DisconnectAsync("Disconnected");
        allowClose = true;
        Close();
    }

    private void ReportConnectionError(string heading, string message)
    {
        if (exitRequested)
            return;
        if (Visible)
            MessageBox.Show(this, message, heading, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else
            tray.ShowBalloonTip(4000, heading, message, ToolTipIcon.Warning);
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !IsDisposed;
        if (release)
        {
            probe?.Cancel();
            monitor.Dispose();
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
        }
        base.Dispose(disposing);
        if (release)
        {
            trayIcon.Dispose();
            windowIcon.Dispose();
        }
    }
}
