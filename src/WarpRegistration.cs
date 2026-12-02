using System.Diagnostics;

namespace LinkTunnel;

internal static class WarpRegistration
{
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "engine", "wgcf", "wgcf.exe");

    public static async Task<WarpProfile> RegisterAsync(CancellationToken token = default)
    {
        if (!File.Exists(EnginePath))
            throw new FileNotFoundException(L.T("WARP registration engine is missing. Extract the entire Hummingbird ZIP."));
        var temporary = Path.Combine(Path.GetTempPath(), "Hummingbird-Warp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            await RunAsync(temporary, ["register", "--accept-tos", "--model", "PC", "--name", "Hummingbird"], token);
            await RunAsync(temporary, ["generate", "--profile", "wgcf-profile.conf", "--keepalive", "25"], token);
            var profilePath = Path.Combine(temporary, "wgcf-profile.conf");
            if (!File.Exists(profilePath))
                throw new InvalidOperationException(L.T("WARP registration did not create a WireGuard profile."));
            var profile = await File.ReadAllTextAsync(profilePath, token);
            return WarpProfile.Parse(profile);
        }
        finally
        {
            try { Directory.Delete(temporary, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task RunAsync(string workingDirectory, string[] arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(EnginePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException(L.T("Could not start the WARP registration engine."));
        var outputTask = process.StandardOutput.ReadToEndAsync(token);
        var errorTask = process.StandardError.ReadToEndAsync(token);
        try
        {
            await process.WaitForExitAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            await process.WaitForExitAsync();
            throw;
        }
        var output = (await outputTask).Trim();
        var error = (await errorTask).Trim();
        if (process.ExitCode == 0)
            return;
        var details = string.Join("\n", new[] { error, output }.Where(value => value.Length > 0));
        if (details.Length > 1200)
            details = details[..1200];
        throw new InvalidOperationException(L.F("WARP registration failed: {0}", L.Ltr(details)));
    }
}
