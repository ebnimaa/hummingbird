using System.Security.Cryptography;

namespace LinkTunnel;

internal static class UpdateErrorMessage
{
    public static string For(Exception error) => error switch
    {
        CryptographicException => L.T("The download could not be verified. Nothing was installed. Please try again."),
        OperationCanceledException => L.T("The update download was cancelled or timed out. Nothing was installed."),
        HttpRequestException => L.T("Hummingbird could not reach the GitHub update. Check your connection and try again."),
        InvalidDataException => L.T("The update package is invalid or incomplete. Nothing was installed."),
        IOException => L.T("Windows could not save or install the update. Check free space and folder permissions, then try again."),
        UnauthorizedAccessException => L.T("Windows could not access the update files. Check folder permissions and try again."),
        PlatformNotSupportedException => L.T("This Windows version does not provide the components needed to install the update."),
        _ => L.T("The update could not be installed. Your current Hummingbird version is still available.")
    };
}

internal static class UpdateRecoveryText
{
    public static string For(string? log) =>
        log?.Contains("Restore failed", StringComparison.OrdinalIgnoreCase) == true ||
        log?.Contains("Could not preserve the failed installation", StringComparison.OrdinalIgnoreCase) == true
            ? L.T("The update failed and the previous version could not be fully restored. Contact support before retrying. Recovery folders were left beside Hummingbird.")
            : L.T("The update did not finish, so Hummingbird restored the previous version. If the problem repeats, copy this support report.");
}
