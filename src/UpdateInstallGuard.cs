namespace LinkTunnel;

internal static class UpdateInstallGuard
{
    public static bool CanInstall(bool hadTunnel, bool disconnected) =>
        !hadTunnel || disconnected;
}
