namespace LinkTunnel;

internal sealed partial class MainWindow
{
    private readonly CheckBox geminiIpv6Only = new() { Text = L.T("Gemini over WARP uses IPv6 only"), AutoSize = true };

    private async Task SaveGeminiRoutingAsync()
    {
        if (restoringProfile || CurrentProfile is not { } current)
            return;
        var replacement = current with { GeminiIpv6Only = geminiIpv6Only.Checked };
        if (!TryCommitProfiles(savedProfiles with
        {
            Profiles = savedProfiles.Profiles.Select(profile => profile.Id == current.Id ? replacement : profile).ToArray()
        }, replaceItems: false))
            return;
        if (tunnel is not null && replacement.WarpEnabled)
            await ReconnectWithWarpAsync();
    }
}
