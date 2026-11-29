using System.Diagnostics;
using Microsoft.Win32;

namespace LinkTunnel;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        L.Use(L.Load(L.SettingsPath));
        using var instance = new Mutex(true, @"Local\LinkTunnel-Windows", out var first);
        if (!first)
        {
            if (EventWaitHandle.TryOpenExisting(@"Local\LinkTunnel-ShowWindow", out var running))
            {
                using (running) running.Set();
            }
            else
                L.Message(null, L.T("A VPN window is already running. Close the earlier build before opening Hummingbird."),
                    L.T(DashboardTheme.AppName), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LinkTunnel-ShowWindow");
        while (true)
        {
            using var window = new MainWindow();
            _ = window.Handle;
            var registration = ThreadPool.RegisterWaitForSingleObject(showWindow, (_, _) =>
            {
                try { window.BeginInvoke(window.OpenWindow); }
                catch (InvalidOperationException) { }
            }, null, Timeout.Infinite, executeOnlyOnce: false);
            try { Application.Run(window); }
            finally { registration.Unregister(null); }
            if (window.RequestedLanguage is not { } persian)
                break;
            L.Use(persian);
        }
    }
}

internal sealed partial class MainWindow : Form
{
    private readonly ComboBox profiles = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill,
        DisplayMember = nameof(SavedProfile.Name) };
    private readonly Button addProfile = new() { Text = L.T("Add profile…"), AutoSize = true };
    private readonly Button editProfile = new() { Text = L.T("Edit"), AutoSize = true };
    private readonly Button removeProfile = new() { Text = L.T("Remove"), AutoSize = true };
    private readonly Label profileLabel = DashboardTheme.Label(L.T("Saved profiles"), 12, true);
    private readonly ComboBox mode = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ListBox apps = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly Button connect = new() { Text = L.T("Connect"), AutoSize = true };
    private readonly Button test = new() { Text = L.T("Start test"), AutoSize = true, Enabled = false };
    private readonly Button chooseApps = new() { Text = L.T("Apps"), AutoSize = true };
    private readonly Label status = DashboardTheme.Label(L.T("Disconnected"), 10, true);
    private readonly Label latency = DashboardTheme.Label(L.T("— ms"), 19, true);
    private readonly Label samples = DashboardTheme.Label(L.T("No samples"), 9, color: DashboardTheme.Muted);
    private readonly Label probeSummary = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label splitInfo = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly CheckBox lowLatency = new() { Text = L.T("Low latency (VLESS REALITY)"), AutoSize = true };
    private readonly System.Windows.Forms.Timer monitor = new() { Interval = 1000 };
    private readonly TrafficMonitor traffic = new();
    private readonly TrafficGraph graph = new();
    private readonly EngineLog engineLog = new();
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem trayOpen = new(L.T("Open Hummingbird"));
    private readonly ToolStripMenuItem trayLogs = new(L.T("Engine logs"));
    private readonly ToolStripMenuItem trayConnect = new(L.T("Connect"));
    private readonly ToolStripMenuItem trayDisconnect = new(L.T("Disconnect"));
    private readonly ToolStripMenuItem trayCancel = new(L.T("Cancel connection")) { Available = false };
    private readonly ToolStripMenuItem trayExit = new(L.T("Exit"));
    private readonly Icon trayIcon = DashboardTheme.LoadIcon(16);
    private readonly Icon windowIcon = DashboardTheme.LoadIcon(48);
    private LogDialog? logDialog;
    private CancellationTokenSource? probe;
    private CancellationTokenSource? startup;
    private long connectedAt;
    private ITunnelSession? tunnel;
    private Task? connectionOperation;
    private readonly Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, CancellationToken, Task<ITunnelSession>>? customConnectTunnel;
    private readonly ProfileStore profileStore;
    private readonly string languageSettingsPath;
    private SavedProfiles savedProfiles = SavedProfiles.Empty;
    private bool profilesAvailable;
    private bool busy;
    private bool exitRequested;
    private bool allowClose;
    private bool loadingTraffic;
    private bool showedTrayHint;
    private bool dialogOpen;
    private bool restoringProfile;
    internal bool? RequestedLanguage { get; private set; }

    public MainWindow() : this(new ProfileStore()) { }

    internal MainWindow(ProfileStore profileStore,
        Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, CancellationToken, Task<ITunnelSession>>? connectTunnel = null,
        bool showTray = true, string? languageSettingsPath = null)
    {
        this.profileStore = profileStore;
        this.languageSettingsPath = languageSettingsPath ?? L.SettingsPath;
        customConnectTunnel = connectTunnel;
        Text = L.T(DashboardTheme.AppName);
        ClientSize = new Size(966, 660);
        MinimumSize = new Size(810, 610);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        Font = new Font("Segoe UI", 10);
        Icon = windowIcon;

        mode.Items.AddRange([L.T("Tunnel all apps"), L.T("Only tunnel selected apps"), L.T("Bypass selected apps")]);
        mode.SelectedIndex = 0;
        profiles.AccessibleName = L.T("Saved profiles");
        apps.AccessibleName = L.T("Selected apps and games");
        mode.AccessibleName = L.T("Split tunnel mode");
        status.Text = connectTunnel is not null || File.Exists(Tunnel.EnginePath) ? L.T("Disconnected") : L.T("Engine setup required");
        BuildDashboard();
        SetupTray(showTray);

        mode.SelectedIndexChanged += (_, _) => SaveProfileSettings();
        lowLatency.CheckedChanged += (_, _) => SaveProfileSettings();
        addProfile.Click += (_, _) => { using var dialog = new ProfileDialog(AddSavedProfile); ShowSettingsDialog(dialog); };
        editProfile.Click += (_, _) => EditSavedProfile();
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
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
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
        var canCancel = startup is { IsCancellationRequested: false } && !exitRequested;
        mode.Enabled = editable && hasProfile;
        profiles.Enabled = editable && profilesAvailable && profiles.Items.Count > 0;
        addProfile.Enabled = editable && profilesAvailable;
        editProfile.Enabled = removeProfile.Enabled = profiles.Enabled && hasProfile;
        lowLatency.Enabled = editable && hasProfile;
        chooseApps.Enabled = editable && hasProfile;
        appCount.Text = L.F("{0} selected", L.Number(apps.Items.Count));
        logsButton.Enabled = !exitRequested;
        languageButton.Enabled = ready;
        connect.Enabled = canCancel || (ready && (tunnel is not null || hasProfile));
        connect.Text = startup is { IsCancellationRequested: true } ? L.T("Cancelling…")
            : canCancel ? L.T("Cancel connection")
            : tunnel is null ? L.T("Connect") : L.T("Disconnect");
        test.Enabled = ready && tunnel is not null;
        test.Text = probe is null ? L.T("Start test") : L.T("Stop test");
        splitInfo.Text = split ? L.T("Windows DNS uses the tunnel in both split modes.")
            : L.T("All apps use the tunnel.");
        status.BackColor = tunnel is null ? DashboardTheme.Input : DashboardTheme.ActiveBackground;
        status.ForeColor = tunnel is null ? DashboardTheme.Muted : DashboardTheme.Active;
        tray.Text = L.T(DashboardTheme.AppName) + " · " + (exitRequested ? L.T("Exiting…") : status.Text);
        trayOpen.Enabled = !exitRequested && !dialogOpen;
        trayLogs.Enabled = !exitRequested;
        trayConnect.Enabled = ready && hasProfile && tunnel is null;
        trayDisconnect.Enabled = ready && tunnel is not null;
        trayCancel.Available = startup is not null;
        trayCancel.Enabled = canCancel;
        trayExit.Enabled = !exitRequested && !dialogOpen;
    }

    private void ShowLogs()
    {
        if (exitRequested || IsDisposed)
            return;
        if (logDialog is { IsDisposed: false })
        {
            if (logDialog.WindowState == FormWindowState.Minimized)
                logDialog.WindowState = FormWindowState.Normal;
            logDialog.BringToFront();
            logDialog.Activate();
            return;
        }
        logDialog = new LogDialog(engineLog) { Icon = windowIcon };
        logDialog.FormClosed += (_, _) => logDialog = null;
        logDialog.Show(this);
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
            ? (profiles.Items.Count > 0 ? L.T("Saved profiles") : L.T("No saved profiles"))
            : L.T("Saved profiles unavailable");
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
            L.Message(this, L.T("Could not update the saved profiles. Check access to the profile storage folder."),
                L.T("Saved profiles"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

        var nameToSave = GetProfileName(shareLink, name, null, out _);
        var added = new SavedProfile(Guid.NewGuid(), nameToSave, shareLink);
        CommitProfiles(new([.. savedProfiles.Profiles, added], added.Id));
    }

    private string GetProfileName(string shareLink, string name, Guid? editedId, out Dictionary<string, object> parsed)
    {
        parsed = Profile.Parse(shareLink, out var suggestedName);
        if (name.Length == 0)
            name = new string(suggestedName.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
        if (name.Length == 0)
            name = $"{((string)parsed["type"]).ToUpperInvariant()} · {parsed["server"]}";
        var baseName = name;
        for (var number = 2; savedProfiles.Profiles.Any(profile => profile.Id != editedId &&
            profile.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); number++)
            name = $"{baseName} ({number})";
        return name;
    }

    private void EditSavedProfile()
    {
        if (profiles.SelectedItem is not SavedProfile selected)
            return;
        var current = savedProfiles.Profiles.Single(profile => profile.Id == selected.Id);
        using var dialog = new ProfileDialog((newLink, name) =>
        {
            var link = newLink.Length == 0 ? current.Link : newLink;
            if (savedProfiles.Profiles.Any(profile => profile.Id != current.Id && profile.Link == link))
                throw new FormatException(L.T("This link is already saved in another profile."));
            var replacement = current with { Link = link, Name = GetProfileName(link, name, current.Id, out var parsed) };
            if (replacement.LowLatency && newLink.Length > 0 && !LowLatency.Supports(parsed))
                replacement = replacement with { LowLatency = false };
            CommitProfiles(new(savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray(),
                current.Id));
        }, current);
        ShowSettingsDialog(dialog);
    }

    private void RemoveSavedProfile()
    {
        if (profiles.SelectedItem is not SavedProfile selected || L.Message(this,
            L.F("Remove “{0}” from saved profiles?", L.Isolate(selected.Name)), L.T("Remove profile"),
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
            L.Message(this, L.T("Could not save the settings for this profile."), L.T("Saved profiles"),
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
        if (startup is { IsCancellationRequested: false } connecting)
        {
            status.Text = L.T("Cancelling…");
            connecting.Cancel();
            RefreshControls();
            return Task.CompletedTask;
        }
        if (busy || exitRequested || dialogOpen)
            return Task.CompletedTask;
        connectionOperation = ToggleConnectionAsync();
        return connectionOperation;
    }

    private async Task ToggleConnectionAsync()
    {
        if (tunnel is not null)
        {
            await DisconnectAsync(L.T("Disconnected"));
            return;
        }
        if (profiles.SelectedItem is not SavedProfile selectedProfile)
            return;
        using var cancellation = new CancellationTokenSource();
        busy = true;
        startup = cancellation;
        status.Text = L.T("Starting tunnel…");
        RefreshControls();
        try
        {
            var selected = (SplitMode)mode.SelectedIndex;
            if (selected != SplitMode.All && apps.Items.Count == 0)
                throw new InvalidOperationException(L.T("Add at least one app for this split-tunnel mode."));
            var parsed = Profile.Parse(selectedProfile.Link);
            var choices = apps.Items.Cast<AppTarget>().ToArray();
            var active = customConnectTunnel is not null
                ? await customConnectTunnel(parsed, selected, choices, lowLatency.Checked, cancellation.Token)
                : await Tunnel.ConnectAsync(parsed, selected, choices, lowLatency.Checked, cancellation.Token,
                    engineLog, Profile.ExtractSpiderX(selectedProfile.Link));
            if (cancellation.IsCancellationRequested)
            {
                await active.DisposeAsync();
                cancellation.Token.ThrowIfCancellationRequested();
            }
            tunnel = active;
            connectedAt = Stopwatch.GetTimestamp();
            status.Text = lowLatency.Checked ? L.T("Low latency active") : L.T("Tunnel active");
            latency.Text = L.T("— ms");
            samples.Text = L.T("No samples");
            probeSummary.Text = "";
            traffic.Reset();
            graph.Reset(connected: true);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            status.Text = L.T("Connection cancelled");
        }
        catch (Exception e)
        {
            status.Text = L.T("Disconnected");
            ReportConnectionError(L.T("Could not connect"), e.Message);
        }
        finally
        {
            startup = null;
            busy = false;
            RefreshControls();
        }
    }

    private async Task DisconnectAsync(string result)
    {
        busy = true;
        probe?.Cancel();
        probe = null;
        latency.Text = L.T("— ms");
        samples.Text = L.T("No samples");
        probeSummary.Text = "";
        status.Text = L.T("Stopping…");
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
            status.Text = L.T("Disconnect reported an error");
            ReportConnectionError(L.T("Could not disconnect"), e.Message);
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
        var history = new Queue<(double? Duration, string Label)>();
        latency.Text = L.T("Testing…");
        samples.Text = L.T("Waiting for the first sample");
        probeSummary.Text = "";
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                double? duration = null;
                var sample = L.T("Failed");
                var error = "";
                try
                {
                    duration = await active.ProbeAsync(cancellation.Token);
                    sample = L.F("{0} ms", L.Number(duration.Value));
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
                catch (OperationCanceledException) { sample = L.T("Timeout"); error = L.T("Timed out"); }
                catch (HttpRequestException e) { error = e.InnerException != null &&
                    e.Message == "REALITY verification failed" ? L.T(e.Message) : L.T("Probe failed"); }
                if (cancellation.IsCancellationRequested)
                    break;
                latency.Text = error.Length > 0 ? error : sample;
                history.Enqueue((duration, sample));
                if (history.Count > 6)
                    history.Dequeue();
                samples.Text = string.Join("  ·  ", history.Select(result => result.Label));
                var sorted = history.Where(result => result.Duration.HasValue)
                    .Select(result => result.Duration.GetValueOrDefault()).Order().ToArray();
                var median = sorted.Length == 0 ? "—" : L.F("{0} ms",
                    L.Number((sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2));
                probeSummary.Text = L.F("Median {0}  ·  {1}/{2} probes failed", median,
                    L.Number(history.Count - sorted.Length), L.Number(history.Count));
                await Task.Delay(1000, cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(probe, cancellation))
            {
                probe = null;
                if (!IsDisposed)
                {
                    if (history.Count == 0)
                    {
                        latency.Text = L.T("— ms");
                        samples.Text = L.T("No samples");
                    }
                    RefreshControls();
                }
            }
        }
    }

    private async Task MonitorTunnelAsync()
    {
        if (exitRequested || busy || tunnel is not { } active)
            return;
        if (!active.Running)
        {
            connectionOperation = DisconnectAsync(L.T("Engine stopped"));
            await connectionOperation;
            return;
        }
        graph.SetUptime(Stopwatch.GetElapsedTime(connectedAt));
        if (loadingTraffic)
            return;
        loadingTraffic = true;
        try
        {
            var sample = await active.ReadTrafficAsync();
            if (!IsDisposed && ReferenceEquals(active, tunnel))
            {
                var rate = traffic.Observe(sample);
                if (sample is { } counters)
                    graph.UpdateTraffic(counters, rate);
            }
        }
        finally { loadingTraffic = false; }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || IsDisposed || !IsHandleCreated)
            return;
        try { BeginInvoke(async () => await MonitorTunnelAsync()); }
        catch (InvalidOperationException) { }
    }

    private void SetupTray(bool showTray)
    {
        trayMenu.Items.AddRange([trayOpen, trayLogs, new ToolStripSeparator(), trayConnect, trayDisconnect, trayCancel, new ToolStripSeparator(), trayExit]);
        trayMenu.RightToLeft = L.Persian ? RightToLeft.Yes : RightToLeft.No;
        DashboardTheme.StyleMenu(trayMenu);
        tray.ContextMenuStrip = trayMenu;
        tray.Icon = trayIcon;
        tray.Text = L.T(DashboardTheme.AppName);
        tray.Visible = showTray;
        tray.DoubleClick += (_, _) => OpenWindow();
        trayOpen.Click += (_, _) => OpenWindow();
        trayLogs.Click += (_, _) => ShowLogs();
        trayConnect.Click += async (_, _) => await ChangeConnectionAsync();
        trayDisconnect.Click += async (_, _) => await ChangeConnectionAsync();
        trayCancel.Click += async (_, _) => await ChangeConnectionAsync();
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
            tray.ShowBalloonTip(2500, L.T("Hummingbird is in the tray"), L.T("Right-click its icon for connection controls and Exit."), ToolTipIcon.Info);
        }
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            if (tunnel is { } active)
            {
                tunnel = null;
                try { active.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3)); }
                catch (AggregateException) { }
            }
            return;
        }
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
        startup?.Cancel();
        RefreshControls();
        if (connectionOperation is { } pending)
            await pending;
        if (tunnel is not null)
            await DisconnectAsync(L.T("Disconnected"));
        allowClose = true;
        Close();
    }

    private void ReportConnectionError(string heading, string message)
    {
        if (exitRequested)
            return;
        if (Visible)
            L.Message(this, message, heading, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else
            tray.ShowBalloonTip(4000, heading, message, ToolTipIcon.Warning);
    }

    private void ChangeLanguage()
    {
        if (busy || exitRequested || dialogOpen)
            return;
        if (tunnel is not null)
        {
            L.Message(this, L.T("Disconnect to change the display language."), L.T("Language"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var persian = !L.Persian;
        try { L.Save(languageSettingsPath, persian); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            L.Message(this, L.T("Could not save the language preference."), L.T("Language"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        RequestedLanguage = persian;
        allowClose = true;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        var release = disposing && !IsDisposed;
        if (release)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            startup?.Cancel();
            probe?.Cancel();
            logDialog?.Close();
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
