namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private readonly Button subscriptionsTabButton = new() { Text = L.T("Subscriptions") };
    private readonly Panel subscriptionsPage = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ListBox subscriptionList = new() { Dock = DockStyle.Fill, IntegralHeight = false, DisplayMember = nameof(SavedSubscription.Name) };
    private readonly TextBox subscriptionName = new() { Dock = DockStyle.Fill, MaxLength = 80 };
    private readonly TextBox subscriptionUrl = new()
    {
        Dock = DockStyle.Fill, UseSystemPasswordChar = true, RightToLeft = RightToLeft.No, MaxLength = 8192
    };
    private readonly Button addSubscription = new() { Text = L.T("Add and import") };
    private readonly Button refreshSubscription = new() { Text = L.T("Refresh") };
    private readonly Button removeSubscription = new() { Text = L.T("Remove") };
    private readonly Label subscriptionStatus = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private readonly Label subscriptionCount = DashboardTheme.Label("", 9, color: DashboardTheme.Muted);
    private CancellationTokenSource? subscriptionRequest;

    private Control BuildSubscriptionsPage()
    {
        var page = Stack(3);
        page.RowStyles[1] = new(SizeType.Percent, 100);
        page.Controls.Add(PageHeader("Subscriptions"), 0, 0);

        var columns = Columns(48, 52);
        var sources = new DashboardCard(1, 4) { Margin = new(0, 0, 12, 0) };
        sources.ColumnStyles.Add(new(SizeType.Percent, 100));
        sources.RowStyles.Add(new(SizeType.AutoSize));
        sources.RowStyles.Add(new(SizeType.Percent, 100));
        sources.RowStyles.Add(new(SizeType.AutoSize));
        sources.RowStyles.Add(new(SizeType.AutoSize));
        sources.Controls.Add(DashboardTheme.Label(L.T("Saved subscriptions"), 12, true), 0, 0);
        DashboardTheme.StyleList(subscriptionList);
        subscriptionList.AccessibleName = L.T("Saved subscriptions");
        subscriptionList.BorderStyle = BorderStyle.None;
        subscriptionList.Margin = new(0, 8, 0, 5);
        sources.Controls.Add(subscriptionList, 0, 1);
        sources.Controls.Add(subscriptionCount, 0, 2);
        sources.Controls.Add(ActionRow(refreshSubscription, removeSubscription), 0, 3);
        columns.Controls.Add(sources, 0, 0);

        var form = new DashboardCard(1, 8) { Margin = Padding.Empty };
        form.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var index = 0; index < 7; index++)
            form.RowStyles.Add(new(SizeType.AutoSize));
        form.RowStyles.Add(new(SizeType.Percent, 100));
        form.Controls.Add(DashboardTheme.Label(L.T("Add subscription"), 12, true), 0, 0);
        styleField(subscriptionUrl, "Subscription URL", 1);
        styleField(subscriptionName, "Name (optional)", 3);
        DashboardTheme.StyleButton(addSubscription, primary: true);
        addSubscription.Margin = new(0, 9, 0, 8);
        form.Controls.Add(addSubscription, 0, 5);
        var note = DashboardTheme.Label(L.T("Imports VLESS and VMess from plain-text or Base64 lists."),
            9, color: DashboardTheme.Muted);
        note.MaximumSize = new(250, 0);
        form.Controls.Add(note, 0, 6);
        columns.Controls.Add(form, 1, 0);
        page.Controls.Add(columns, 0, 1);

        subscriptionStatus.Margin = new(0, 10, 0, 0);
        subscriptionStatus.MaximumSize = new(580, 0);
        page.Controls.Add(subscriptionStatus, 0, 2);
        return page;

        void styleField(TextBox input, string label, int row)
        {
            form.Controls.Add(DashboardTheme.Label(L.T(label), 9, true), 0, row);
            input.AccessibleName = L.T(label);
            form.Controls.Add(DashboardTheme.InputFrame(input), 0, row + 1);
        }
    }

    private void WireSubscriptions()
    {
        subscriptionsTabButton.Click += (_, _) => SelectTab(2);
        subscriptionList.SelectedIndexChanged += (_, _) => RefreshSubscriptionControls();
        subscriptionUrl.TextChanged += (_, _) => RefreshSubscriptionControls();
        addSubscription.Click += async (_, _) => await ImportSubscriptionAsync(add: true);
        refreshSubscription.Click += async (_, _) => await ImportSubscriptionAsync(add: false);
        removeSubscription.Click += (_, _) => RemoveSelectedSubscription();
    }

    private void ShowSubscriptions()
    {
        var selected = (subscriptionList.SelectedItem as SavedSubscription)?.Id;
        subscriptionList.Items.Clear();
        subscriptionList.Items.AddRange(savedProfiles.Subscriptions ?? []);
        var index = Array.FindIndex(savedProfiles.Subscriptions ?? [], item => item.Id == selected);
        subscriptionList.SelectedIndex = index < 0 && subscriptionList.Items.Count > 0 ? 0 : index;
    }

    private void RefreshSubscriptionControls()
    {
        var selected = subscriptionList.SelectedItem as SavedSubscription;
        var request = subscriptionRequest;
        var ready = profilesAvailable && ReadyForChanges;
        addSubscription.Enabled = ready && subscriptionUrl.Text.Trim().Length > 0;
        refreshSubscription.Text = L.T(request is null ? "Refresh" : "Cancel");
        refreshSubscription.Enabled = request is not null ? !request.IsCancellationRequested : ready && selected is not null;
        removeSubscription.Enabled = ready && selected is not null && !IsUsingSubscription(selected);
        subscriptionList.Enabled = ready;
        subscriptionName.Enabled = subscriptionUrl.Enabled = ready;
        subscriptionCount.Text = selected is null ? L.T("No subscriptions saved.")
            : L.F("{0} imported profiles", L.Number(savedProfiles.Profiles.Count(profile => profile.SubscriptionId == selected.Id)));
    }

    private bool IsUsingSubscription(SavedSubscription source) => tunnel is not null && CurrentProfile?.SubscriptionId == source.Id;

    private async Task ImportSubscriptionAsync(bool add)
    {
        if (subscriptionRequest is { } current)
        {
            current.Cancel();
            RefreshSubscriptionControls();
            return;
        }
        if (!profilesAvailable || !ReadyForChanges)
            return;
        SavedSubscription source;
        if (add)
        {
            if (!Subscriptions.TryUrl(subscriptionUrl.Text.Trim(), out var url))
            {
                subscriptionStatus.Text = L.T("Enter a valid HTTP or HTTPS subscription URL.");
                return;
            }
            var name = subscriptionName.Text.Trim();
            source = (savedProfiles.Subscriptions ?? []).FirstOrDefault(candidate => candidate.Url == url.AbsoluteUri)
                ?? new(Guid.NewGuid(), name.Length > 0 ? name : url.IdnHost, url.AbsoluteUri);
        }
        else if (subscriptionList.SelectedItem is SavedSubscription selected)
        {
            source = selected;
        }
        else
        {
            return;
        }

        using var request = new CancellationTokenSource();
        subscriptionRequest = request;
        subscriptionStatus.Text = L.T("Downloading subscription…");
        RefreshControls();
        try
        {
            var result = await Subscriptions.FetchAsync(new Uri(source.Url), request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed || exitRequested)
                return;
            var updated = Subscriptions.Apply(savedProfiles, source, result, tunnel is null ? null : CurrentProfile?.Id);
            if (!TryCommitProfiles(updated))
            {
                subscriptionStatus.Text = L.T("Could not save subscription profiles.");
                return;
            }
            var sources = savedProfiles.Subscriptions!;
            subscriptionList.SelectedIndex = Array.FindIndex(sources, item => item.Id == source.Id);
            subscriptionStatus.Text = L.F("Subscription updated · {0} usable · {1} skipped",
                L.Number(result.Nodes.Length), L.Number(result.Skipped));
            if (add)
                subscriptionUrl.Clear();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (!IsDisposed && !exitRequested)
                subscriptionStatus.Text = L.T("Subscription download cancelled.");
        }
        catch (HttpRequestException error)
        {
            if (!IsDisposed && !exitRequested)
                subscriptionStatus.Text = error.StatusCode is { } code
                    ? L.F("Subscription server returned HTTP {0}.", L.Number((int)code))
                    : L.T("Could not download the subscription. Check your connection.");
        }
        catch (Exception error) when (error is FormatException or IOException or TimeoutException)
        {
            if (!IsDisposed && !exitRequested)
                subscriptionStatus.Text = error is IOException
                    ? L.T("Could not download the subscription. Check your connection.") : error.Message;
        }
        finally
        {
            subscriptionRequest = null;
            if (!IsDisposed)
                RefreshControls();
        }
    }

    private void RemoveSelectedSubscription()
    {
        if (!ReadyForChanges || subscriptionList.SelectedItem is not SavedSubscription source || IsUsingSubscription(source)
            || L.Message(this, L.T("Remove this subscription and its imported profiles?"), L.T("Subscriptions"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (!ReadyForChanges || IsUsingSubscription(source))
            return;
        var remaining = savedProfiles.Profiles.Where(profile => profile.SubscriptionId != source.Id).ToArray();
        var selected = remaining.Any(profile => profile.Id == savedProfiles.SelectedId) ? savedProfiles.SelectedId : remaining.FirstOrDefault()?.Id;
        if (TryCommitProfiles(savedProfiles with
        {
            Profiles = remaining, SelectedId = selected,
            Subscriptions = (savedProfiles.Subscriptions ?? []).Where(item => item.Id != source.Id).ToArray()
        }))
            subscriptionStatus.Text = L.T("Subscription removed.");
    }
}
