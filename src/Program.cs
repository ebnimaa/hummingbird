using System.Diagnostics;
using System.Net;
using Microsoft.Win32;

namespace LinkTunnel;

internal static class Program
{
    internal static string? UpdateRecoveryMessage { get; private set; }

    internal static string? TakeUpdateRecoveryMessage()
    {
        var message = UpdateRecoveryMessage;
        UpdateRecoveryMessage = null;
        return message;
    }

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
            RegisterUpdateReadyWhenShown(window);
            var registration = ThreadPool.RegisterWaitForSingleObject(showWindow, (s, e) =>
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

    private static void SignalUpdateReady()
    {
        var marker = Environment.GetEnvironmentVariable("HUMMINGBIRD_UPDATE_READY_FILE");
        if (!string.IsNullOrWhiteSpace(marker))
        {
            try
            {
                var path = Path.GetFullPath(marker);
                File.WriteAllText(path, "ready");
                Environment.SetEnvironmentVariable("HUMMINGBIRD_UPDATE_READY_FILE", null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException)
            {
            }

        }
        var updateLog = Path.Combine(Path.GetTempPath(), "Hummingbird-update.log");
        try
        {
            if (File.Exists(updateLog))
            {
                UpdateRecoveryMessage = File.ReadAllText(updateLog);
                File.Delete(updateLog);
            }

        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static void RegisterUpdateReadyWhenShown(Form window) =>
        window.Shown += (_, _) => SignalUpdateReady();
}

internal sealed partial class MainWindow : Form
{
    private readonly StatusPill statusPill = new();
    private readonly ToolTip controlHints = new() { ShowAlways = true, InitialDelay = 500 };
    private readonly Label profileRoute = DashboardTheme.Label("", 8.5f, color: DashboardTheme.Muted);
    private readonly Button overviewTabButton = new() { Text = L.T("Overview") };
    private readonly Button routingTabButton = new() { Text = L.T("Routing") };
    private readonly Button menuButton = new() { Text = L.T("App menu") };
    private readonly ContextMenuStrip appMenu = new();
    private readonly ToolStripMenuItem menuLogs = new(L.T("Engine logs"));
    private readonly ToolStripMenuItem menuSetup = new(L.T("Setup guide"));
    private readonly ToolStripMenuItem menuUpdates = new(L.T("Check for updates"));
    private readonly ToolStripMenuItem menuHide = new(L.T("Hide to tray"));
    private readonly ToolStripMenuItem menuLanguage = new(L.Persian ? "English" : "فارسی");
    private int activeTab;
    private readonly Panel overviewPage = new() { Dock = DockStyle.Fill, BackColor = DashboardTheme.Background };
    private readonly Panel routingPage = new() { Dock = DockStyle.Fill, BackColor = DashboardTheme.Background, Visible = false };
    private readonly ComboBox profiles = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill,
        DisplayMember = nameof(SavedProfile.Name) };
    private readonly Button addProfile = new() { Text = "+" };
    private readonly Button profileMenuButton = new() { Text = "⋯" };
    private readonly ContextMenuStrip profileMenu = new();
    private readonly ToolStripMenuItem editProfileItem = new(L.T("Edit profile"));
    private readonly ToolStripMenuItem removeProfileItem = new(L.T("Remove profile"));
    private readonly Button connect = new() { Text = L.T("Connect"), Dock = DockStyle.Fill };
    private readonly ToggleSwitch lowLatency = new();
    private readonly Label lowLatencySubtext = DashboardTheme.Label(L.T("VLESS REALITY mux"), 8.5f, color: DashboardTheme.Muted);
    private readonly Label splitSummary = DashboardTheme.Label(L.T("All apps"), 8.5f, color: DashboardTheme.Muted);
    private readonly Button splitQuickLink = new() { Text = L.T("Configure") };

    private readonly TrafficGraph traffic = new();
    private readonly TrafficMonitor trafficMonitor = new();
    private readonly Label pingValue = DashboardTheme.Label("—", 24, strong: true);
    private readonly Label pingStatus = DashboardTheme.Label(L.T("Connect to test latency."), 9, color: DashboardTheme.Muted);
    private readonly Label pingMedian = DashboardTheme.Label(L.T("Median: —"), 9, color: DashboardTheme.Muted);
    private readonly Button test = new() { Text = L.T("Start test"), Enabled = false };

    private readonly ComboBox mode = new DarkDropdown { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ListBox appList = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly Label appCount = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button apps = new() { Text = L.T("Choose apps…") };

    private readonly ToggleSwitch warpRoutingToggle = new();
    private readonly StatusPill warpPill = new();
    private readonly Label warpDetail = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Button warpFindIp = new() { Text = L.T("Find working WARP IP") };
    private readonly Button warpRegisterButton = new() { Text = L.T("Register WARP") };
    private readonly Button warpConfigButton = new() { Text = L.T("Config…") };
    private readonly TextBox warpDomains = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.FixedSingle, RightToLeft = RightToLeft.No
    };
    private readonly Button saveWarpDomains = new() { Text = L.T("Save domains") };
    private readonly Label warpDomainsHint = DashboardTheme.Label("", 8.5f, color: DashboardTheme.Muted);

    private readonly System.Windows.Forms.Timer monitor = new() { Interval = 1000 };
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
    private CancellationTokenSource? warpOperation;
    private long connectedAt;
    private ITunnelSession? tunnel;
    private Task? connectionOperation;
    private readonly Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, WireGuardProfile?, CancellationToken, Task<ITunnelSession>>? customConnectTunnel;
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
    private bool selectedRequiresXray;
    private bool selectedSupportsLowLatency;
    private Guid? pendingWarpProfileId;
    private Task? secondHopTask;
    private string currentStatusText = L.T("Disconnected");
    private string? warpExitIp;
    private string? warpStatusMessage;
    private bool warpHasError;
    internal bool? RequestedLanguage { get; private set; }

    public MainWindow() : this(new ProfileStore()) { }

    internal MainWindow(ProfileStore profileStore,
        Func<Dictionary<string, object>, SplitMode, AppTarget[], bool, WireGuardProfile?, CancellationToken, Task<ITunnelSession>>? connectTunnel = null,
        bool showTray = true, string? languageSettingsPath = null)
    {
        this.profileStore = profileStore;
        this.languageSettingsPath = languageSettingsPath ?? L.SettingsPath;
        customConnectTunnel = connectTunnel;
        Text = L.T(DashboardTheme.AppName);
        ClientSize = new Size(1020, 620);
        MinimumSize = new Size(880, 560);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        DashboardTheme.StyleWindow(this);
        L.Apply(this);
        Font = new Font("Segoe UI", 10);
        Icon = windowIcon;

        profiles.AccessibleName = L.T("Saved profiles");
        appList.AccessibleName = L.T("Selected apps and games");
        mode.AccessibleName = L.T("Split tunnel mode");
        currentStatusText = connectTunnel is not null || File.Exists(Tunnel.EnginePath)
            ? L.T("Disconnected") : L.T("Engine setup required");

        BuildLayout();
        SetupMenus();
        SetupTray(showTray);
        WireSubscriptions();
        WireProton();
        controlHints.SetToolTip(overviewTabButton, "Ctrl+1");
        controlHints.SetToolTip(routingTabButton, "Ctrl+2");
        controlHints.SetToolTip(subscriptionsTabButton, "Ctrl+3");
        controlHints.SetToolTip(addProfile, L.T("Add profile"));
        controlHints.SetToolTip(profileMenuButton, L.T("Edit profile"));
        controlHints.SetToolTip(connect, "Ctrl+Enter");
        controlHints.SetToolTip(menuButton, L.T("Engine logs") + " · Ctrl+L");

        overviewTabButton.Click += (s, e) => SelectTab(0);
        routingTabButton.Click += (s, e) => SelectTab(1);
        splitQuickLink.Click += (s, e) => SelectTab(1);
        menuButton.Click += (s, e) => appMenu.Show(menuButton, new Point(0, menuButton.Height));
        profileMenuButton.Click += (s, e) => profileMenu.Show(profileMenuButton, new Point(0, profileMenuButton.Height));

        mode.SelectedIndexChanged += (s, e) => SaveProfileSettings();
        lowLatency.CheckedChanged += (s, e) => SaveProfileSettings();
        warpRoutingToggle.CheckedChanged += async (s, e) => await RunSecondHopActionAsync(() => OnWarpToggledAsync(warpRoutingToggle.Checked));
        warpFindIp.Click += async (s, e) => await FindOrCancelWarpAsync();
        warpRegisterButton.Click += async (s, e) => await RunSecondHopActionAsync(() => RegisterWarpInlineAsync());
        warpConfigButton.Click += async (s, e) => await RunSecondHopActionAsync(ConfigureWarpAsync);
        saveWarpDomains.Click += async (s, e) => await RunSecondHopActionAsync(SaveWarpDomainsAsync);
        geminiIpv6Only.CheckedChanged += async (_, _) => await RunSecondHopActionAsync(SaveGeminiRoutingAsync);

        addProfile.Click += (s, e) =>
        {
            if (!profilesAvailable)
            {
                LoadProfiles(reportErrors: true);
                return;
            }
            using var dialog = new ProfileDialog(AddSavedProfile);
            ShowSettingsDialog(dialog);
        };
        profiles.SelectedIndexChanged += (s, e) =>
        {
            if (!restoringProfile && profiles.SelectedItem is SavedProfile selected && selected.Id != savedProfiles.SelectedId)
            {
                warpExitIp = null;
                warpStatusMessage = null;
                warpHasError = false;
                TryCommitProfiles(savedProfiles with { SelectedId = selected.Id }, replaceItems: false);
            }
        };
        apps.Click += (s, e) => ChooseApps();
        connect.Click += async (s, e) => await ChangeConnectionAsync();
        test.Click += async (s, e) => await ToggleProbeAsync();
        monitor.Tick += async (s, e) => await MonitorTunnelAsync();
        FormClosing += OnClosing;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        LoadProfiles(reportErrors: false);
        Shown += (_, _) => OfferOnboarding();
        Shown += (_, _) => OfferUpdateRecovery();
        RefreshControls();
        monitor.Start();
    }

    private void LoadProfiles(bool reportErrors)
    {
        try
        {
            savedProfiles = profileStore.Load();
            profilesAvailable = true;
            currentStatusText = customConnectTunnel is not null || File.Exists(Tunnel.EnginePath)
                ? L.T("Disconnected") : L.T("Engine setup required");
        }
        catch (Exception error) when (ProfileStore.IsStorageError(error))
        {
            profilesAvailable = false;
            currentStatusText = L.T("Profile storage unavailable");
            if (reportErrors)
                ReportConnectionError(L.T("Saved profiles"),
                    L.T("Could not read the saved profiles. Check access to Windows profile storage, then retry."));
        }
        ShowSavedProfiles();
    }

    private void SetupMenus()
    {
        appMenu.Items.AddRange([menuUpdates, menuSetup, menuLogs, menuHide, new ToolStripSeparator(), menuLanguage]);
        appMenu.RightToLeft = L.Persian ? RightToLeft.Yes : RightToLeft.No;
        DashboardTheme.StyleMenu(appMenu);
        menuSetup.Click += (s, e) => ShowOnboarding(force: true);
        menuUpdates.Click += async (s, e) => await CheckForUpdatesAsync();
        menuLogs.Click += (s, e) => ShowLogs();
        menuHide.Click += (s, e) => HideToTray();
        menuLanguage.Click += (s, e) => ChangeLanguage();

        profileMenu.Items.AddRange([editProfileItem, removeProfileItem]);
        profileMenu.RightToLeft = L.Persian ? RightToLeft.Yes : RightToLeft.No;
        DashboardTheme.StyleMenu(profileMenu);
        editProfileItem.Click += (s, e) => EditSavedProfile();
        removeProfileItem.Click += (s, e) => RemoveSavedProfile();
    }

    private SavedProfile? CurrentProfile =>
        profiles.SelectedItem is SavedProfile entry
            ? Array.Find(savedProfiles.Profiles, profile => profile.Id == entry.Id)
            : null;

    private bool HasPendingWarp(SavedProfile? profile) =>
        profile is { Warp: null } && pendingWarpProfileId == profile.Id;

    private bool ReadyForChanges =>
        !busy && !exitRequested && !dialogOpen && secondHopTask is null && warpOperation is null && subscriptionRequest is null;

    private void RefreshControls()
    {
        var warpBusy = warpOperation is not null;
        var ready = ReadyForChanges;
        var editable = ready && tunnel is null;
        var current = CurrentProfile;
        var hasProfile = current is not null;
        profileRoute.Text = L.T(!profilesAvailable ? "Retry to open your saved profiles."
            : current?.ProtonEnabled == true ? "AI & Spotify via Proton VPN"
            : current?.WarpEnabled == true ? "AI & Spotify via Cloudflare WARP" : "VLESS or VMess");
        var hasWarpProfile = current?.Warp is not null;
        var warpOn = (current?.WarpEnabled == true && hasWarpProfile) || HasPendingWarp(current);
        var canCancel = startup is { IsCancellationRequested: false } && !exitRequested;

        mode.Enabled = editable && hasProfile;
        profiles.Enabled = editable && profilesAvailable && profiles.Items.Count > 0;
        addProfile.Enabled = editable;
        addProfile.Text = profilesAvailable ? "+" : L.T("Retry");
        addProfile.AccessibleName = L.T(profilesAvailable ? "Add profile" : "Retry");
        controlHints.SetToolTip(addProfile, addProfile.AccessibleName);
        profileMenuButton.Enabled = editable && hasProfile;
        editProfileItem.Enabled = removeProfileItem.Enabled = editable && hasProfile;
        lowLatency.Enabled = editable && selectedSupportsLowLatency;
        lowLatencySubtext.Text = L.T(selectedRequiresXray ? "Uses Xray for this profile"
            : selectedSupportsLowLatency || !hasProfile ? "VLESS REALITY mux" : "Unavailable for this profile");
        warpRoutingToggle.Enabled = ready && hasProfile;
        apps.Enabled = editable && hasProfile;
        appCount.Text = L.F("{0} selected", L.Number(appList.Items.Count));

        menuLogs.Enabled = !exitRequested;
        menuSetup.Enabled = ReadyForChanges;
        menuUpdates.Enabled = ReadyForChanges;
        menuHide.Enabled = !exitRequested && !dialogOpen;
        menuLanguage.Enabled = ready && tunnel is null;

        connect.Enabled = canCancel || (ready && (tunnel is not null || hasProfile));
        connect.Text = startup is { IsCancellationRequested: true } ? L.T("Cancelling…")
            : canCancel ? L.T("Cancel connection")
            : tunnel is null ? L.T("Connect") : L.T("Disconnect");
        test.Enabled = ready && tunnel is not null;
        test.Text = probe is null ? L.T("Start test") : L.T("Stop test");

        // Split summary on Overview
        var splitMode = (SplitMode)mode.SelectedIndex;
        splitSummary.Text = splitMode switch
        {
            SplitMode.Include => L.F("Only {0} apps tunneled", L.Number(appList.Items.Count)),
            SplitMode.Exclude => L.F("{0} apps bypassed", L.Number(appList.Items.Count)),
            _ => L.T("All apps")
        };

        // Header status pill
        if (tunnel is not null)
            statusPill.SetState(currentStatusText, DashboardTheme.Active, DashboardTheme.ActiveBackground, Color.FromArgb(42, 118, 108));
        else if (busy || warpBusy)
            statusPill.SetState(currentStatusText, DashboardTheme.Warning, DashboardTheme.WarningBackground, DashboardTheme.Border);
        else
            statusPill.SetState(currentStatusText, DashboardTheme.Muted, DashboardTheme.Input, DashboardTheme.Border);

        // WARP status across Overview + Routing
        UpdateWarpPresentation(current, hasWarpProfile, warpOn, warpBusy, ready);
        RefreshProtonControls(current, ready);
        geminiIpv6Only.Enabled = ready && hasProfile && CurrentProfile?.ProtonEnabled != true;
        RefreshSubscriptionControls();

        tray.Text = L.T(DashboardTheme.AppName) + " · " + (exitRequested ? L.T("Exiting…") : currentStatusText);
        trayOpen.Enabled = !exitRequested && !dialogOpen;
        trayLogs.Enabled = !exitRequested;
        trayConnect.Enabled = ready && hasProfile && tunnel is null;
        trayDisconnect.Enabled = ready && tunnel is not null;
        trayCancel.Available = startup is not null;
        trayCancel.Enabled = canCancel;
        trayExit.Enabled = !exitRequested && !dialogOpen;
    }

    private void UpdateWarpPresentation(SavedProfile? current, bool hasWarpProfile, bool warpOn, bool warpBusy, bool ready)
    {
        if (warpBusy)
        {
            var text = warpStatusMessage ?? L.T("Working on WARP…");
            warpPill.SetState(L.T("Searching…"), DashboardTheme.Warning, DashboardTheme.WarningBackground);
            warpDetail.Text = text;
            warpDetail.ForeColor = DashboardTheme.Muted;
            warpFindIp.Text = L.T("Cancel");
            warpFindIp.Enabled = !exitRequested;
            warpRegisterButton.Enabled = false;
            warpConfigButton.Enabled = false;
            warpDomains.Enabled = false;
            saveWarpDomains.Enabled = false;
            return;
        }

        warpFindIp.Text = L.T("Find working WARP IP");
        warpRegisterButton.Text = hasWarpProfile ? L.T("Re-register") : L.T("Register WARP");
        warpRegisterButton.Enabled = ready && current is not null && tunnel is IWarpTunnelSession;
        warpConfigButton.Enabled = ready && current is not null;
        warpFindIp.Enabled = ready && tunnel is IWarpTunnelSession && hasWarpProfile && current?.WarpEnabled == true;
        warpDomains.Enabled = ready && hasWarpProfile;
        saveWarpDomains.Enabled = ready && hasWarpProfile;

        if (!warpOn)
        {
            var failure = warpHasError ? warpStatusMessage : null;
            if (failure is null)
                warpPill.SetState(L.T("WARP off"), DashboardTheme.Muted, DashboardTheme.Input);
            else
                warpPill.SetState(L.T("WARP issue"), DashboardTheme.Error, DashboardTheme.ErrorBackground);
            warpDetail.Text = failure ?? (hasWarpProfile
                ? L.F("Saved endpoint: {0}", L.Ltr(current!.Warp!.Endpoint))
                : L.T("Turn on WARP to route AI sites (Gemini, ChatGPT, Claude) and Spotify through Cloudflare WARP."));
            warpDetail.ForeColor = failure is null ? DashboardTheme.Muted : DashboardTheme.Error;
            return;
        }

        if (HasPendingWarp(current))
        {
            warpPill.SetState(L.T("Auto-setup"), DashboardTheme.Active, DashboardTheme.ActiveBackground);
            warpDetail.Text = L.T("WARP will register automatically as soon as your VPN connects.");
            warpDetail.ForeColor = DashboardTheme.Muted;
            return;
        }

        if (tunnel is null)
        {
            warpPill.SetState(L.T("Ready"), DashboardTheme.Active, DashboardTheme.ActiveBackground);
            warpDetail.Text = L.F("Endpoint: {0}", L.Ltr(current!.Warp!.Endpoint));
            warpDetail.ForeColor = DashboardTheme.Muted;
            return;
        }

        // Connected with WARP active

        if (warpHasError)
        {
            var err = warpStatusMessage ?? L.T("WARP check failed.");
            warpPill.SetState(L.T("WARP issue"), DashboardTheme.Error, DashboardTheme.ErrorBackground);
            warpDetail.Text = err;
            warpDetail.ForeColor = DashboardTheme.Error;
        }
        else if (warpExitIp is not null)
        {
            warpPill.SetState(L.F("WARP · {0}", L.Ltr(warpExitIp)), DashboardTheme.Active, DashboardTheme.ActiveBackground);
            warpDetail.Text = warpStatusMessage ?? L.F("Endpoint: {0}", L.Ltr(current!.Warp!.Endpoint));
            warpDetail.ForeColor = DashboardTheme.Muted;
        }
        else
        {
            warpPill.SetState(L.T("Checking…"), DashboardTheme.Warning, DashboardTheme.WarningBackground);
            warpDetail.Text = L.T("Verifying WARP exit IP through the tunnel…");
            warpDetail.ForeColor = DashboardTheme.Muted;
        }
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
        logDialog.FormClosed += (s, e) => logDialog = null;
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
            var selected = CurrentProfile;
            mode.SelectedIndex = (int)(selected?.Mode ?? SplitMode.All);
            selectedRequiresXray = false;
            selectedSupportsLowLatency = false;
            if (selected is not null)
            {
                try
                {
                    var parsed = Profile.Parse(selected.Link);
                    selectedRequiresXray = Profile.RequiresXray(parsed);
                    selectedSupportsLowLatency = XrayBridge.SupportsAcceleration(parsed);
                }
                catch (FormatException) { }
            }
            lowLatency.Checked = selectedSupportsLowLatency && selected?.LowLatency == true;
            geminiIpv6Only.Checked = selected?.GeminiIpv6Only ?? true;
            var warpChecked = (selected?.WarpEnabled == true && selected.Warp is not null)
                || HasPendingWarp(selected);
            warpRoutingToggle.Checked = warpChecked;
            protonToggle.Checked = selected?.ProtonEnabled == true;
            protonIpv6.Checked = selected?.Proton?.Ipv6Enabled == true;
            RestoreProviderPanel(selected);
            warpDomains.Text = selected?.Warp?.CustomDomains is { Length: > 0 } domains
                ? string.Join(Environment.NewLine, domains)
                : "";
            appList.Items.Clear();
            appList.Items.AddRange(selected?.SelectedApps ?? []);
        }
        finally { restoringProfile = false; }
        if (replaceItems)
            ShowSubscriptions();
        RefreshControls();
    }

    private void CommitProfiles(SavedProfiles next, bool replaceItems = true)
    {
        profileStore.Save(next);
        savedProfiles = next;
        ShowSavedProfiles(replaceItems);
    }

    private bool TryCommitProfiles(SavedProfiles next, bool replaceItems = true)
    {
        try { CommitProfiles(next, replaceItems); return true; }
        catch (Exception e) when (ProfileStore.IsStorageError(e))
        {
            ShowSavedProfiles();
            L.Message(this, L.T("Could not update the saved profiles. Check access to the profile storage folder."),
                L.T("Saved profiles"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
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
        CommitProfiles(savedProfiles with { Profiles = [.. savedProfiles.Profiles, added], SelectedId = added.Id });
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
        if (CurrentProfile is not { } current)
            return;
        using var dialog = new ProfileDialog((newLink, name) =>
        {
            var link = newLink.Length == 0 ? current.Link : newLink;
            if (savedProfiles.Profiles.Any(profile => profile.Id != current.Id && profile.Link == link))
                throw new FormatException(L.T("This link is already saved in another profile."));
            var replacement = current with
            {
                Link = link,
                Name = GetProfileName(link, name, current.Id, out var parsed),
                SubscriptionId = current.Link == link ? current.SubscriptionId : null
            };
            if (replacement.LowLatency && newLink.Length > 0 && !XrayBridge.SupportsAcceleration(parsed))
                replacement = replacement with { LowLatency = false };
            CommitProfiles(savedProfiles with
            {
                Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray(),
                SelectedId = current.Id
            });
        }, current);
        ShowSettingsDialog(dialog);
    }

    private void RemoveSavedProfile()
    {
        if (!ReadyForChanges || tunnel is not null || CurrentProfile is not { } selected || L.Message(this,
            L.F("Remove “{0}” from saved profiles?", L.Isolate(selected.Name)), L.T("Remove profile"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (!ReadyForChanges || tunnel is not null || CurrentProfile?.Id != selected.Id)
            return;
        var remaining = savedProfiles.Profiles.Where(profile => profile.Id != selected.Id).ToArray();
        var selectedId = remaining.Length == 0 ? (Guid?)null : remaining[Math.Min(profiles.SelectedIndex, remaining.Length - 1)].Id;
        TryCommitProfiles(savedProfiles with { Profiles = remaining, SelectedId = selectedId });
    }

    private void ChooseApps()
    {
        using var chooser = new AppPicker(appList.Items.Cast<AppTarget>());
        if (ShowSettingsDialog(chooser) == DialogResult.OK)
            ApplyAppSelection(chooser.Selection);
    }

    private void ApplyAppSelection(AppTarget[] selection)
    {
        restoringProfile = true;
        try
        {
            appList.Items.Clear();
            appList.Items.AddRange(selection);
            if (appList.Items.Count > 0 && mode.SelectedIndex == (int)SplitMode.All)
                mode.SelectedIndex = (int)SplitMode.Exclude;
        }
        finally { restoringProfile = false; }
        SaveProfileSettings();
    }

    private void SaveProfileSettings()
    {
        if (restoringProfile || CurrentProfile is not { } current)
            return;
        var warpEnabled = warpRoutingToggle.Checked && current.Warp is not null;
        var replacement = current with
        {
            Mode = (SplitMode)mode.SelectedIndex,
            SelectedApps = appList.Items.Cast<AppTarget>().ToArray(),
            LowLatency = lowLatency.Checked,
            WarpEnabled = warpEnabled,
            ProtonEnabled = current.ProtonEnabled && !warpEnabled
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
            if (replacement.ProtonEnabled != current.ProtonEnabled)
                ShowSavedProfiles(replaceItems: false);
            RefreshControls();
        }
        catch (Exception e) when (ProfileStore.IsStorageError(e))
        {
            ShowSavedProfiles();
            L.Message(this, L.T("Could not save the settings for this profile."), L.T("Saved profiles"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SetWarpToggle(bool isChecked)
    {
        restoringProfile = true;
        try
        {
            warpRoutingToggle.Checked = isChecked;
        }
        finally { restoringProfile = false; }
    }

    private async Task RunSecondHopActionAsync(Func<Task> action)
    {
        if (restoringProfile || !ReadyForChanges)
            return;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        secondHopTask = completion.Task;
        RefreshControls();
        try { await action(); }
        finally
        {
            secondHopTask = null;
            completion.SetResult();
            if (!IsDisposed)
                RefreshControls();
        }
    }

    private async Task OnWarpToggledAsync(bool desired)
    {
        if (restoringProfile || CurrentProfile is not { } current)
            return;
        SetWarpToggle(desired);

        if (!desired)
        {
            if (HasPendingWarp(current))
                pendingWarpProfileId = null;
            warpExitIp = null;
            warpStatusMessage = null;
            warpHasError = false;
            SaveProfileSettings();
            if (tunnel is not null)
                await ReconnectWithWarpAsync();
            return;
        }

        // Turning WARP ON
        if (current.Warp is not null)
        {
            SaveProfileSettings();
            if (tunnel is not null)
                await ReconnectWithWarpAsync();
            return;
        }

        // No WARP profile yet: ask one-time consent and either register now (if connected) or on connect!
        var consent = L.Message(this,
            L.T("Registering WARP creates a free Cloudflare WARP profile via Cloudflare's API and agrees to Cloudflare's Terms of Service. Continue?"),
            L.T("Enable WARP"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (consent != DialogResult.Yes)
        {
            SetWarpToggle(false);
            RefreshControls();
            return;
        }

        if (tunnel is IWarpTunnelSession)
        {
            await RegisterWarpInlineAsync(skipPrompt: true);
        }
        else
        {
            pendingWarpProfileId = current.Id;
            RefreshControls();
        }
    }

    private async Task RegisterWarpInlineAsync(bool skipPrompt = false)
    {
        if (CurrentProfile is not { } current || tunnel is not IWarpTunnelSession active || warpOperation is not null)
            return;
        if (!skipPrompt)
        {
            var prompt = current.Warp is null
                ? L.T("Registering WARP creates a free Cloudflare WARP profile via Cloudflare's API and agrees to Cloudflare's Terms of Service. Continue?")
                : L.T("Replace the current WARP profile with a newly registered Cloudflare WARP device? This agrees to Cloudflare's Terms of Service. Continue?");
            if (L.Message(this, prompt, L.T("Register WARP"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
        }

        using var cts = new CancellationTokenSource();
        warpOperation = cts;
        warpHasError = false;
        warpStatusMessage = L.T("Registering WARP through your VPN…");
        currentStatusText = L.T("Registering WARP…");
        RefreshControls();
        try
        {
            var registered = await active.RegisterWarpAsync(cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (current.Warp?.CustomDomains is { Length: > 0 } existingDomains)
                registered = registered with { CustomDomains = existingDomains };
            var latest = CurrentProfile ?? current;
            var replacement = latest with { Warp = registered, WarpEnabled = true, ProtonEnabled = false };
            if (HasPendingWarp(latest))
                pendingWarpProfileId = null;
            if (!TryCommitProfiles(savedProfiles with
            {
                Profiles = savedProfiles.Profiles.Select(profile => profile.Id == latest.Id ? replacement : profile).ToArray(),
                SelectedId = latest.Id
            }, replaceItems: false))
                return;
            warpOperation = null;
            await ReconnectWithWarpAsync();
        }
        catch (OperationCanceledException)
        {
            warpStatusMessage = L.T("WARP registration cancelled.");
            if (current.Warp is null)
                SetWarpToggle(false);
        }
        catch (Exception error)
        {
            warpHasError = true;
            warpStatusMessage = error.Message;
            if (current.Warp is null)
                SetWarpToggle(false);
        }
        finally
        {
            if (HasPendingWarp(current))
                pendingWarpProfileId = null;
            warpOperation = null;
            if (current.Warp is null && CurrentProfile?.Warp is null)
                SetWarpToggle(false);
            if (tunnel is not null)
                currentStatusText = CurrentProfile?.ProtonEnabled == true ? L.T("Tunnel active · Proton selected")
                    : CurrentProfile?.WarpEnabled == true ? L.T("WARP + tunnel active")
                    : lowLatency.Checked ? L.T("Low latency active") : L.T("Tunnel active");
            RefreshControls();
        }
    }

    private Task ReconnectWithWarpAsync() => ReconnectForSecondHopAsync(L.T("Applying WARP…"));

    private async Task ReconnectForSecondHopAsync(string status)
    {
        if (tunnel is null || exitRequested)
            return;
        currentStatusText = status;
        RefreshControls();
        await DisconnectAsync(L.T("Disconnected"));
        await ToggleConnectionAsync();
    }

    private Task FindOrCancelWarpAsync()
    {
        if (warpOperation is not null)
        {
            warpOperation.Cancel();
            return Task.CompletedTask;
        }
        return RunSecondHopActionAsync(OnWarpFindIpClickedAsync);
    }

    private async Task OnWarpFindIpClickedAsync()
    {
        if (tunnel is not IWarpTunnelSession || CurrentProfile?.Warp is null)
            return;

        using var cts = new CancellationTokenSource();
        warpOperation = cts;
        warpHasError = false;
        warpStatusMessage = L.T("Checking WARP exit IP…");
        currentStatusText = L.T("Checking WARP…");
        RefreshControls();
        try
        {
            var updated = await RefreshWarpIpAsync(message =>
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed || warpOperation != cts || cts.IsCancellationRequested)
                                return;
                            warpStatusMessage = message;
                            RefreshControls();
                        });
                    }
                    catch (InvalidOperationException) { }
                }
            }, cts.Token);
            if (updated is null)
                warpHasError = true;
        }
        catch (OperationCanceledException)
        {
            warpStatusMessage = L.T("WARP IP search cancelled.");
        }
        catch (Exception error)
        {
            warpHasError = true;
            warpStatusMessage = error.Message;
        }
        finally
        {
            warpOperation = null;
            if (tunnel is not null)
                currentStatusText = (CurrentProfile?.WarpEnabled == true && CurrentProfile.Warp is not null)
                    ? L.T("WARP + tunnel active")
                    : lowLatency.Checked ? L.T("Low latency active") : L.T("Tunnel active");
            RefreshControls();
        }
    }

    private async Task SaveWarpDomainsAsync()
    {
        if (CurrentProfile is not { } current || current.Warp is null)
            return;
        var parsed = WarpProfile.ParseDomains(warpDomains.Text);
        var updatedWarp = current.Warp with { CustomDomains = parsed.Length > 0 ? parsed : null };
        var replacement = current with { Warp = updatedWarp };
        if (!TryCommitProfiles(savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray(),
            SelectedId = current.Id
        }, replaceItems: false))
            return;
        if (tunnel is not null && replacement.WarpEnabled)
            await ReconnectWithWarpAsync();
    }

    private async Task ConfigureWarpAsync()
    {
        if (CurrentProfile is not { } current)
            return;
        var active = tunnel;
        Func<CancellationToken, Task<WarpProfile>>? registerWarp = active is IWarpTunnelSession singBox
            ? token => singBox.RegisterWarpAsync(token)
            : null;
        Func<Action<string>, CancellationToken, Task<WarpProfile?>>? refreshWarp =
            active is IWarpTunnelSession && current.WarpEnabled
                ? RefreshWarpIpAsync
                : null;
        using var dialog = new WarpDialog(current.Warp, registerWarp, refreshWarp);
        if (ShowSettingsDialog(dialog) != DialogResult.OK)
        {
            if (dialog.SavedDirectly)
                ShowSavedProfiles(replaceItems: false);
            return;
        }
        var latest = CurrentProfile ?? current;
        if (dialog.SavedDirectly && !dialog.Removed && dialog.Profile == latest.Warp)
        {
            ShowSavedProfiles(replaceItems: false);
            return;
        }
        var replacement = dialog.Removed
            ? latest with { Warp = null, WarpEnabled = false }
            : dialog.Profile is { } configured
                ? latest with { Warp = configured, WarpEnabled = true, ProtonEnabled = false }
                : latest;
        if (HasPendingWarp(latest))
            pendingWarpProfileId = null;
        if (!TryCommitProfiles(savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == latest.Id ? replacement : profile).ToArray(),
            SelectedId = latest.Id
        }, replaceItems: false))
            return;
        if (tunnel is not null)
            await ReconnectWithWarpAsync();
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
            currentStatusText = L.T("Cancelling…");
            connecting.Cancel();
            RefreshControls();
            return Task.CompletedTask;
        }
        if (!ReadyForChanges)
            return Task.CompletedTask;
        connectionOperation = ToggleConnectionAsync();
        return connectionOperation;
    }

    private async Task ToggleConnectionAsync(
        CancellationToken cancellationToken = default,
        bool reportErrors = true,
        WarpProfile? warpOverride = null)
    {
        if (exitRequested)
            return;
        if (tunnel is not null)
        {
            await DisconnectAsync(L.T("Disconnected"));
            return;
        }
        if (CurrentProfile is not { } selectedProfile)
            return;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        busy = true;
        startup = cancellation;
        warpExitIp = null;
        warpStatusMessage = null;
        warpHasError = false;
        currentStatusText = L.T("Starting tunnel…");
        RefreshControls();
        bool shouldAutoRegister = HasPendingWarp(selectedProfile) && warpOverride is null;
        try
        {
            var selected = (SplitMode)mode.SelectedIndex;
            if (selected == SplitMode.Include && appList.Items.Count == 0)
                throw new InvalidOperationException(L.T("Add at least one app for this split-tunnel mode."));
            var parsed = Profile.Parse(selectedProfile.Link);
            var choices = appList.Items.Cast<AppTarget>().ToArray();
            var warpProfile = warpOverride ?? (selectedProfile.WarpEnabled ? selectedProfile.Warp : null);
            var protonProfile = warpProfile is null && selectedProfile.ProtonEnabled ? selectedProfile.Proton : null;
            var useLowLatency = lowLatency.Checked && XrayBridge.SupportsAcceleration(parsed);
            var active = customConnectTunnel is not null
                ? await customConnectTunnel(parsed, selected, choices, useLowLatency, (WireGuardProfile?)protonProfile ?? warpProfile, cancellation.Token)
                : await Tunnel.ConnectAsync(parsed, selected, choices, useLowLatency, cancellation.Token,
                    engineLog, Profile.ExtractSpiderX(selectedProfile.Link), warpProfile, selectedProfile.GeminiIpv6Only, protonProfile);
            if (cancellation.IsCancellationRequested)
            {
                await active.DisposeAsync();
                cancellation.Token.ThrowIfCancellationRequested();
            }
            tunnel = active;
            connectedAt = Stopwatch.GetTimestamp();
            currentStatusText = protonProfile is not null ? L.T("Tunnel active · Proton selected")
                : warpProfile is not null ? L.T("WARP + tunnel active")
                : Profile.RequiresXray(parsed) ? L.T("Xray tunnel active")
                : lowLatency.Checked ? L.T("Low latency active") : L.T("Tunnel active");
            pingValue.Text = "—";
            pingMedian.Text = L.T("Median: —");
            pingStatus.Text = L.T("Ready to test latency.");
            trafficMonitor.Reset();
            traffic.Reset(connected: true);

            if (warpProfile is not null && warpOverride is null && active is IWarpTunnelSession warpTunnel)
                _ = CheckWarpStatusAsync(warpTunnel);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            currentStatusText = L.T("Connection cancelled");
        }
        catch (Exception e)
        {
            currentStatusText = L.T("Disconnected");
            if (reportErrors)
                ReportConnectionError(L.T("Could not connect"), e.Message);
        }
        finally
        {
            startup = null;
            busy = false;
            RefreshControls();
        }

        if (shouldAutoRegister && !exitRequested && tunnel is not null && !cancellation.IsCancellationRequested)
            await RegisterWarpInlineAsync(skipPrompt: true);
    }

    private async Task CheckWarpStatusAsync(IWarpTunnelSession active)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            var ip = await active.GetWarpExitIpAsync(cts.Token);
            if (IsDisposed || warpOperation is not null || !ReferenceEquals(tunnel, active))
                return;
            warpExitIp = ip;
            warpHasError = false;
            warpStatusMessage = null;
            RefreshControls();
        }
        catch (Exception error)
        {
            if (IsDisposed || warpOperation is not null || !ReferenceEquals(tunnel, active))
                return;
            warpExitIp = null;
            warpHasError = true;
            warpStatusMessage = error.Message;
            RefreshControls();
        }
    }

    private async Task<WarpProfile?> RefreshWarpIpAsync(Action<string> report, CancellationToken token)
    {
        const int maxAttempts = 5;
        if (tunnel is not IWarpTunnelSession active)
            throw new InvalidOperationException(L.T("Connect to your VPN before refreshing WARP."));
        if (CurrentProfile is not { } selectedProfile)
            throw new InvalidOperationException(L.T("Select a profile before refreshing WARP."));
        var warp = selectedProfile.Warp ?? throw new InvalidOperationException(L.T("WARP is not active."));

        string? originalIp = null;
        try
        {
            originalIp = await active.GetWarpExitIpAsync(token);
            token.ThrowIfCancellationRequested();
            warpExitIp = originalIp;
            report(L.F("Current WARP IP: {0}", L.Ltr(originalIp)));
            var alreadyReachable = await active.IsGeminiAccessibleAsync(token);
            token.ThrowIfCancellationRequested();
            if (alreadyReachable)
            {
                report(L.F("Gemini is already reachable through WARP at {0}.", L.Ltr(originalIp)));
                return warp;
            }
        }
        catch (Exception e) when (!token.IsCancellationRequested &&
            e is (HttpRequestException or TaskCanceledException or IOException or InvalidOperationException))
        {
            report(L.T("Current WARP exit did not respond. Rotating endpoint…"));
        }

        var rotateEndpoints = WarpProfile.IsBuiltInEndpoint(warp.Endpoint);
        var candidates = rotateEndpoints ? WarpProfile.GetRotationOrder(warp.Endpoint) : [warp.Endpoint];

        var restoreSavedWarp = false;
        try
        {
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var endpoint = candidates[(attempt - 1) % candidates.Length];
                report(L.F("Trying {0} of {1} ({2})…", L.Number(attempt), L.Number(maxAttempts), L.Ltr(endpoint)));
                var candidateWarp = warp with { Endpoint = endpoint };
                restoreSavedWarp = true;
                if (tunnel is not null)
                    await DisconnectAsync(L.T("Disconnected"));
                token.ThrowIfCancellationRequested();
                await ToggleConnectionAsync(token, reportErrors: false, warpOverride: candidateWarp);
                token.ThrowIfCancellationRequested();
                if (tunnel is not IWarpTunnelSession reconnected)
                {
                    report(L.T("Could not reconnect WARP."));
                    continue;
                }

                string newIp;
                try
                {
                    newIp = await reconnected.GetWarpExitIpAsync(token);
                    token.ThrowIfCancellationRequested();
                    warpExitIp = newIp;
                }
                catch (Exception e) when (!token.IsCancellationRequested &&
                    e is (HttpRequestException or TaskCanceledException or IOException or InvalidOperationException))
                {
                    report(attempt < maxAttempts
                        ? L.T("Could not verify the WARP IP. Retrying…")
                        : L.T("Could not verify the WARP IP."));
                    continue;
                }

                bool geminiAccessible;
                try
                {
                    geminiAccessible = await reconnected.IsGeminiAccessibleAsync(token);
                }
                catch (Exception e) when (!token.IsCancellationRequested &&
                    e is (HttpRequestException or TaskCanceledException or IOException or InvalidOperationException))
                {
                    geminiAccessible = false;
                }

                token.ThrowIfCancellationRequested();
                if (geminiAccessible)
                {
                    var updatedProfile = selectedProfile with { Warp = candidateWarp, WarpEnabled = true };
                    if (!TryCommitProfiles(savedProfiles with
                    {
                        Profiles = savedProfiles.Profiles.Select(profile => profile.Id == selectedProfile.Id ? updatedProfile : profile).ToArray(),
                        SelectedId = selectedProfile.Id
                    }, replaceItems: false))
                        throw new InvalidOperationException(L.T("Could not save the working WARP exit."));
                    restoreSavedWarp = false;
                    warpHasError = false;
                    report(L.F("Gemini is reachable through WARP at {0}.", L.Ltr(newIp)));
                    return candidateWarp;
                }

                if (originalIp is not null && !IPAddress.Parse(originalIp).Equals(IPAddress.Parse(newIp)))
                    report(L.F("WARP IP changed to {0}, but the Gemini check still failed.", L.Ltr(newIp)));
                else
                    report(attempt < maxAttempts
                        ? L.T("Gemini check still failed. Retrying…")
                        : L.T("Gemini check still failed."));
                if (attempt < maxAttempts)
                    await Task.Delay(750, token);
            }
            throw new InvalidOperationException(L.T("Could not verify a Gemini response through WARP after 5 tries."));
        }
        finally
        {
            if (restoreSavedWarp && !exitRequested && !IsDisposed)
            {
                if (tunnel is not null)
                    await DisconnectAsync(L.T("Disconnected"));
                await ToggleConnectionAsync(reportErrors: false, warpOverride: warp);
                if (tunnel is not null)
                    warpExitIp = originalIp;
            }
        }
    }

    private async Task<bool> DisconnectAsync(string result)
    {
        busy = true;
        probe?.Cancel();
        probe = null;
        warpExitIp = null;
        warpHasError = false;
        pingValue.Text = "—";
        pingMedian.Text = L.T("Median: —");
        pingStatus.Text = L.T("Connect to test latency.");
        currentStatusText = L.T("Stopping…");
        RefreshControls();
        var active = tunnel;
        trafficMonitor.Reset();
        traffic.Reset(connected: false);
        try
        {
            if (active is not null)
                await active.DisposeAsync();
            tunnel = null;
            currentStatusText = result;
            return true;
        }
        catch (Exception e)
        {
            tunnel = active;
            currentStatusText = L.T("Disconnect reported an error");
            ReportConnectionError(L.T("Could not disconnect"), e.Message);
            return false;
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
        pingValue.Text = L.T("Testing…");
        pingMedian.Text = L.T("Median: —");
        pingStatus.Text = L.T("Waiting for the first sample");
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
                catch (HttpRequestException e)
                {
                    error = e.InnerException != null && e.Message == "REALITY verification failed"
                        ? L.T(e.Message) : L.T("Probe failed");
                }
                if (cancellation.IsCancellationRequested)
                    break;
                pingValue.Text = error.Length > 0 ? error : sample;
                history.Enqueue((duration, sample));
                if (history.Count > 6)
                    history.Dequeue();
                pingStatus.Text = string.Join("  ·  ", history.Select(result => result.Label));
                var sorted = history.Where(result => result.Duration.HasValue)
                    .Select(result => result.Duration.GetValueOrDefault()).Order().ToArray();
                var median = sorted.Length == 0 ? "—" : L.F("{0} ms",
                    L.Number((sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2));
                pingMedian.Text = L.F("Median {0}  ·  {1}/{2} probes failed", median,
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
                        pingValue.Text = "—";
                        pingMedian.Text = L.T("Median: —");
                        pingStatus.Text = L.T("No samples");
                    }
                    RefreshControls();
                }
            }
        }
    }

    private async Task MonitorTunnelAsync()
    {
        if (exitRequested || busy || secondHopTask is not null || warpOperation is not null || dialogOpen || tunnel is not { } active)
            return;
        if (!active.Running)
        {
            connectionOperation = DisconnectAsync(L.T("Engine stopped"));
            await connectionOperation;
            return;
        }
        traffic.SetUptime(Stopwatch.GetElapsedTime(connectedAt));
        if (loadingTraffic)
            return;
        loadingTraffic = true;
        try
        {
            var sample = await active.ReadTrafficAsync();
            if (!IsDisposed && ReferenceEquals(active, tunnel))
            {
                var rate = trafficMonitor.Observe(sample);
                if (sample is { } counters)
                    traffic.UpdateTraffic(counters, rate);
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
        tray.DoubleClick += (s, e) => OpenWindow();
        trayOpen.Click += (s, e) => OpenWindow();
        trayLogs.Click += (s, e) => ShowLogs();
        trayConnect.Click += async (s, e) => await ChangeConnectionAsync();
        trayDisconnect.Click += async (s, e) => await ChangeConnectionAsync();
        trayCancel.Click += async (s, e) => await ChangeConnectionAsync();
        trayExit.Click += async (s, e) => await RequestExitAsync();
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

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData is >= (Keys.Control | Keys.D1) and <= (Keys.Control | Keys.D3))
        {
            SelectTab((int)(keyData & Keys.KeyCode) - (int)Keys.D1);
            return true;
        }
        if (keyData == (Keys.Control | Keys.L))
        {
            ShowLogs();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Enter))
        {
            _ = ChangeConnectionAsync();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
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
            exitRequested = true;
            CancelPendingOperations();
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
        CancelPendingOperations();
        RefreshControls();
        await Task.WhenAll(connectionOperation ?? Task.CompletedTask, secondHopTask ?? Task.CompletedTask);
        if (tunnel is not null)
            await DisconnectAsync(L.T("Disconnected"));
        allowClose = true;
        Close();
    }

    private void CancelPendingOperations()
    {
        startup?.Cancel();
        warpOperation?.Cancel();
        subscriptionRequest?.Cancel();
        probe?.Cancel();
    }

    private void ReportConnectionError(string heading, string message)
    {
        if (exitRequested)
            return;
        if (Visible)
        {
            using var dialog = new ConnectionErrorDialog(heading, message, engineLog.Snapshot());
            ShowSettingsDialog(dialog);
        }
        else
        {
            var diagnostic = ConnectionDiagnostics.Create(heading, message, engineLog.Snapshot());
            tray.ShowBalloonTip(6000, heading, diagnostic.Recommendation, ToolTipIcon.Warning);
        }
    }

    private void OfferOnboarding()
    {
        if (customConnectTunnel is null && profilesAvailable &&
            OnboardingState.ShouldShow(savedProfiles.Profiles.Length))
            ShowOnboarding(force: false);
    }

    private void OfferUpdateRecovery()
    {
        var log = Program.TakeUpdateRecoveryMessage();
        if (log is null)
            return;
        ReportConnectionError(L.T("Update failed"),
            UpdateRecoveryText.For(log));
    }

    private void ShowOnboarding(bool force)
    {
        if (exitRequested || dialogOpen)
            return;
        using var dialog = new OnboardingDialog();
        var result = ShowSettingsDialog(dialog);
        try { OnboardingState.MarkSeen(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (force)
                ReportConnectionError(L.T("Setup guide"), L.T("Could not save the onboarding preference."));
        }
        if (result != DialogResult.OK || exitRequested)
            return;
        using var profile = new ProfileDialog(AddSavedProfile);
        ShowSettingsDialog(profile);
    }

    private async Task CheckForUpdatesAsync()
    {
        if (!ReadyForChanges || exitRequested)
            return;
        dialogOpen = true;
        menuUpdates.Enabled = false;
        RefreshControls();
        try
        {
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var release = await UpdateService.CheckAsync(cancellation.Token);
            if (release is null)
            {
                L.Message(this, L.F("Hummingbird is up to date ({0}).",
                        UpdateService.CurrentVersion.ToString(3)), L.T("Check for updates"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dialog = new UpdateDialog(release, tunnel is not null, InstallUpdateAsync);
            dialogOpen = false;
            RefreshControls();
            ShowSettingsDialog(dialog);
        }

        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or
            InvalidDataException or IOException or System.Text.Json.JsonException)
        {
            ReportConnectionError(L.T("Could not check for updates"),
                L.T("Could not reach the official GitHub release. Check your connection and try again."));
        }
        finally
        {
            dialogOpen = false;
            RefreshControls();
        }
    }

    private async Task<bool> InstallUpdateAsync(DownloadedUpdate update)
    {
        var hadTunnel = tunnel is not null;
        var disconnected = !hadTunnel || await DisconnectAsync(L.T("Disconnected for update"));
        if (!UpdateInstallGuard.CanInstall(hadTunnel, disconnected))
            return false;
        CancelPendingOperations();
        UpdateService.StartInstaller(update);
        exitRequested = true;
        allowClose = true;
        Close();
        return true;
    }

    private void ChangeLanguage()
    {
        if (!ReadyForChanges)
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
            CancelPendingOperations();
            logDialog?.Close();
            monitor.Dispose();
            controlHints.Dispose();
            appMenu.Dispose();
            profileMenu.Dispose();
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
