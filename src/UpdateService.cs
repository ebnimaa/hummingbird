using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace LinkTunnel;

internal sealed record UpdateRelease(
    string Tag,
    string Name,
    string Notes,
    Uri Page,
    Uri Archive,
    Uri Checksum,
    string ArchiveName,
    long ArchiveSize);

internal sealed record DownloadedUpdate(string Path, string Sha256);

internal static class UpdateService
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/ebnimaa/hummingbird/releases/latest";
    private const long MaximumArchiveSize = 200 * 1024 * 1024;

    private static readonly HttpClient Client = CreateClient();

    public static Version CurrentVersion =>
        Normalize(typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0));

    public static async Task<UpdateRelease?> CheckAsync(CancellationToken token)
    {
        using var response = await Client.GetAsync(LatestReleaseUrl, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: token)
            .ConfigureAwait(false) ?? throw new InvalidDataException(L.T("The update service returned an invalid response."));
        if (release.Draft || release.Prerelease)
            return null;
        if (!TryParseTag(release.Tag, out var latest))
            throw new InvalidDataException(L.T("The latest release has an invalid version."));
        var tagPrefix = "Hummingbird-" + release.Tag;
        var archives = release.Assets?.Where(asset =>
            asset.Name.Equals($"{tagPrefix}-Windows-x64-Bundled.zip", StringComparison.OrdinalIgnoreCase)).ToArray() ?? [];
        var checksums = release.Assets?.Where(asset =>
            asset.Name.Equals($"{tagPrefix}-Windows-x64-Bundled-SHA256.txt", StringComparison.OrdinalIgnoreCase)).ToArray() ?? [];
        if (archives.Length != 1 || checksums.Length != 1)
            throw new InvalidDataException(L.T("The latest release is missing its verified download assets."));
        var archive = archives[0];
        var checksum = checksums[0];
        if (archive.Size <= 0 || archive.Size > MaximumArchiveSize)
            throw new InvalidDataException(L.T("The latest release is missing its verified download assets."));
        if (!TryGetGitHubUrl(release.Page, out var page) ||
            !TryGetGitHubUrl(archive.Url, out var archiveUrl) ||
            !TryGetGitHubUrl(checksum.Url, out var checksumUrl))
            throw new InvalidDataException(L.T("The latest release contains an unsafe download URL."));
        if (latest <= CurrentVersion)
            return null;
        return new(release.Tag, release.Name ?? release.Tag, release.Notes ?? "", page,
            archiveUrl, checksumUrl, archive.Name, archive.Size);
    }

    public static async Task<DownloadedUpdate> DownloadAsync(UpdateRelease release, CancellationToken token,
        IProgress<long>? progress = null)
    {
        var expected = await ReadExpectedChecksumAsync(release, token).ConfigureAwait(false);
        var downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        var targetDirectory = Path.Combine(downloads, $"Hummingbird-{release.Tag.TrimStart('v')}");
        Directory.CreateDirectory(targetDirectory);
        var finalPath = Path.Combine(targetDirectory, release.ArchiveName);
        if (File.Exists(finalPath))
            finalPath = Path.Combine(targetDirectory,
                $"{Path.GetFileNameWithoutExtension(release.ArchiveName)}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var temporary = finalPath + ".download";

        try
        {
            using var response = await Client.GetAsync(release.Archive,
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var length = response.Content.Headers.ContentLength;
            if (length is not null && (length <= 0 || length > MaximumArchiveSize || length != release.ArchiveSize))
                throw new InvalidDataException(L.T("The update archive size does not match GitHub's release metadata."));
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[64 * 1024];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaximumArchiveSize || release.ArchiveSize > 0 && total > release.ArchiveSize)
                    throw new InvalidDataException(L.T("The update archive exceeds its expected size."));
                hash.AppendData(buffer.AsSpan(0, read));
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                progress?.Report(total);
            }

            await output.FlushAsync(token).ConfigureAwait(false);
            if (release.ArchiveSize > 0 && total != release.ArchiveSize)
                throw new InvalidDataException(L.T("The update download was incomplete."));
            var actual = Convert.ToHexString(hash.GetHashAndReset());
            if (!expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
                throw new CryptographicException(L.T("The update checksum did not match the GitHub release."));
            output.Close();
            File.Move(temporary, finalPath);
            return new(finalPath, actual);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    public static void StartInstaller(DownloadedUpdate update)
    {
        if (!File.Exists(update.Path))
            throw new FileNotFoundException(L.T("The verified update file could not be found."), update.Path);
        try
        {
            File.Delete(Path.Combine(Path.GetTempPath(), "Hummingbird-update.log"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        var command = ReadInstallerScript();
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));

        var powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(powershell))
            throw new PlatformNotSupportedException(L.T("Windows PowerShell is required to install updates."));
        var installDirectory = CanonicalInstallDirectory(AppContext.BaseDirectory);
        var start = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(installDirectory)!,
            ArgumentList =
            {
                "-NoProfile",
                "-NoLogo",
                "-NonInteractive",
                "-ExecutionPolicy", "Bypass",
                "-EncodedCommand", encoded
            }
        };
        start.Environment["HUMMINGBIRD_UPDATE_ARCHIVE"] = update.Path;
        start.Environment["HUMMINGBIRD_UPDATE_SHA256"] = update.Sha256;
        start.Environment["HUMMINGBIRD_UPDATE_INSTALL"] = installDirectory;
        start.Environment["HUMMINGBIRD_UPDATE_PID"] = Environment.ProcessId.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        if (Process.Start(start) is null)
            throw new InvalidOperationException(L.T("The updater could not be started."));
    }

    internal static string CanonicalInstallDirectory(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrWhiteSpace(root) ||
            Path.TrimEndingDirectorySeparator(full)
                .Equals(Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("Hummingbird cannot update from a drive root directory."));
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
            Path.DirectorySeparatorChar;
    }

    internal static string ReadInstallerScript()
    {
        using var resource = typeof(UpdateService).Assembly.GetManifestResourceStream(
            "Hummingbird.Update-Installation.ps1") ??
            throw new InvalidOperationException(L.T("The built-in updater could not be loaded."));
        using var reader = new StreamReader(resource, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    internal static bool TryParseChecksum(string text, string expectedFile, out string checksum)
    {
        checksum = "";
        foreach (var raw in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            var separator = line.IndexOfAny([' ', '\t']);
            if (separator != 64)
                continue;
            var hash = line[..separator];
            var file = line[separator..].Trim().TrimStart('*');
            if (hash.Length == 64 && file.Equals(expectedFile, StringComparison.OrdinalIgnoreCase) &&
                hash.All(Uri.IsHexDigit))
            {
                checksum = hash;
                return true;
            }
        }
        return false;
    }

    internal static bool TryParseTag(string? tag, out Version version)
    {
        version = new(0, 0);
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        var value = tag.Trim();
        if (value.StartsWith('v'))
            value = value[1..];
        return Version.TryParse(value, out var parsed) &&
            parsed.Build >= 0 && parsed.Revision < 0 &&
            parsed <= new Version(int.MaxValue, int.MaxValue, int.MaxValue) &&
            (version = parsed) is not null;
    }

    private static async Task<string> ReadExpectedChecksumAsync(UpdateRelease release, CancellationToken token)
    {
        var text = await Client.GetStringAsync(release.Checksum, token).ConfigureAwait(false);
        if (!TryParseChecksum(text, release.ArchiveName, out var checksum))
            throw new InvalidDataException(L.T("The GitHub release checksum is invalid."));
        return checksum;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            UseCookies = false,
            UseProxy = true
        }) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hummingbird", CurrentVersion.ToString(3)));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static bool TryGetGitHubUrl(string? value, out Uri url)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps &&
            parsed.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            url = parsed;
            return true;
        }
        url = null!;
        return false;
    }

    private static Version Normalize(Version version) =>
        new(version.Major, version.Minor, version.Build < 0 ? 0 : version.Build);

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string Tag,
        string? Name,
        [property: JsonPropertyName("body")] string? Notes,
        [property: JsonPropertyName("html_url")] string Page,
        bool Draft,
        bool Prerelease,
        GitHubAsset[]? Assets);

    private sealed record GitHubAsset(
        string Name,
        [property: JsonPropertyName("browser_download_url")] string Url,
        long Size);
}
