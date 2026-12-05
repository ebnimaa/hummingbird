namespace LinkTunnel;

internal sealed record ConnectionDiagnostic(string Recommendation, string Report);

internal static class ConnectionDiagnostics
{
    public static ConnectionDiagnostic Create(string heading, string message, string? engineLog)
    {
        var recommendation = Classify(message, engineLog);
        var log = string.IsNullOrWhiteSpace(engineLog)
            ? L.T("No engine output is available.")
            : engineLog.Trim();
        var report = string.Join(Environment.NewLine + Environment.NewLine,
        [
            $"Hummingbird {typeof(ConnectionDiagnostics).Assembly.GetName().Version}",
            $"Windows {Environment.OSVersion.VersionString}",
            heading,
            message,
            L.F("Recommended action: {0}", recommendation),
            L.T("Engine log"),
            log
        ]);
        return new(recommendation, report);
    }

    internal static string Classify(string message, string? engineLog)
    {
        var text = message + Environment.NewLine + engineLog;
        if (Contains(text, "Extract the entire Hummingbird ZIP") ||
            Contains(text, "engine setup required") ||
            Contains(text, "sing-box.exe") && Contains(text, "not found"))
            return L.T("Extract the complete Hummingbird ZIP, including the engine folder, and reopen Hummingbird.");
        if (Contains(text, "reality verification failed"))
            return L.T("Replace the profile with a current share link from your provider, then reconnect.");
        if (Contains(text, "virtual network adapter") ||
            Contains(text, "configure tun interface"))
            return L.T("Restart Windows, confirm that the latest Hummingbird build is approved by your administrator, and try again.");
        if (Contains(text, "WARP IP check did not go through WARP") ||
            Contains(text, "WARP timed out"))
            return L.T("Reconnect WARP. If it still fails, use a base proxy that relays UDP or switch to Proton.");
        if (Contains(text, "UDP") || Contains(text, "handshake") || Contains(text, "wireguard")
            && (Contains(text, "timeout") || Contains(text, "timed out") || Contains(text, "failed")))
            return L.T("The second hop needs UDP. Disconnect WARP or Proton, verify the base profile, and use a base proxy that relays UDP.");
        if (Contains(text, "profile storage") ||
            Contains(text, "saved profiles") && Contains(text, "access"))
            return L.T("Confirm that your Windows account can access Local AppData, close other Hummingbird builds, and retry.");
        if (Contains(text, "dns") || Contains(text, "name resolution"))
            return L.T("Reconnect the base profile. If the failure repeats, try another server or verify DNS access through the provider.");
        return L.T("Reconnect once and copy this support report if the problem repeats.");
    }

    private static bool Contains(string value, string term) =>
        value.Contains(term, StringComparison.OrdinalIgnoreCase);
}
