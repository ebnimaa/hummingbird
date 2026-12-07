using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace LinkTunnel.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData(typeof(CryptographicException), "could not be verified")]
    [InlineData(typeof(HttpRequestException), "could not reach")]
    [InlineData(typeof(InvalidDataException), "invalid or incomplete")]
    [InlineData(typeof(IOException), "could not save or install")]
    public void UpdateErrorsUseNoviceFriendlyMessages(Type errorType, string expected)
    {
        var error = (Exception)Activator.CreateInstance(errorType)!;

        var message = UpdateErrorMessage.For(error);

        Assert.Contains(expected, message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0x", message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Update failed: Restore failed: access denied", "could not be fully restored")]
    [InlineData("Update failed: package did not start", "restored the previous version")]
    public void RecoveryMessageDoesNotClaimSuccessAfterRestoreFailure(string log, string expected) =>
        Assert.Contains(expected, UpdateRecoveryText.For(log), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void InstallDirectoryIsCanonicalAndRejectsDriveRoot()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        var canonical = UpdateService.CanonicalInstallDirectory(Path.Combine(Path.GetTempPath(), "."));

        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), canonical);
        Assert.False(canonical.EndsWith(Path.DirectorySeparatorChar));
        Assert.Throws<InvalidOperationException>(() => UpdateService.CanonicalInstallDirectory(root));
    }

    [Theory]
    [InlineData("v1.4.4", 1, 4, 4)]
    [InlineData("1.5.0", 1, 5, 0)]
    public void ParsesReleaseTags(string text, int major, int minor, int build)
    {
        Assert.True(UpdateService.TryParseTag(text, out var version));
        Assert.Equal(new Version(major, minor, build), version);
    }

    [Theory]
    [InlineData("latest")]
    [InlineData("v1")]
    [InlineData("v1.2.3.4")]
    public void RejectsInvalidReleaseTags(string text) =>
        Assert.False(UpdateService.TryParseTag(text, out _));

    [Fact]
    public void ParsesChecksumForExactArchive()
    {
        const string text =
            "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF  Hummingbird-v1.4.4-Windows-x64-Bundled.zip\r\n";

        Assert.True(UpdateService.TryParseChecksum(
            text, "Hummingbird-v1.4.4-Windows-x64-Bundled.zip", out var checksum));
        Assert.Equal(64, checksum.Length);
    }

    [Fact]
    public void RejectsChecksumForDifferentArchive()
    {
        const string text =
            "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF  other.zip";

        Assert.False(UpdateService.TryParseChecksum(
            text, "Hummingbird-v1.4.4-Windows-x64-Bundled.zip", out _));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    public void UpdateRequiresSuccessfulTeardownWhenTunnelWasActive(
        bool hadTunnel, bool disconnected, bool expected) =>
        Assert.Equal(expected, UpdateInstallGuard.CanInstall(hadTunnel, disconnected));

    [Fact]
    public async Task UpdaterRejectsMissingEngineWithoutReplacingInstallationAndRequestsRelaunch()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadHost("ready");
        fixture.CreateArchive();

        var result = await fixture.RunAsync();

        Assert.NotEqual(0, result);
        Assert.Equal("old", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("recovered-with-log", File.ReadAllText(fixture.RelaunchMarker));
    }

    [Fact]
    public async Task UpdaterRejectsArchiveChangedAfterVerification()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadHost("ready");
        fixture.AddPayloadFile("engine/sing-box.exe", "engine");
        fixture.CreateArchive();

        var result = await fixture.RunAsync(expectedSha256: new('0', 64));

        Assert.NotEqual(0, result);
        Assert.Equal("old", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("recovered-with-log", File.ReadAllText(fixture.RelaunchMarker));
    }

    [Fact]
    public async Task UpdaterReplacesValidatedInstallation()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadHost("ready");
        fixture.AddPayloadFile("engine/sing-box.exe", "engine");
        fixture.CreateArchive();

        var result = await fixture.RunAsync();

        Assert.Equal(0, result);
        Assert.Equal("ready", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("engine", fixture.ReadInstalledFile("engine/sing-box.exe"));
    }

    [Fact]
    public async Task UpdaterRestoresPreviousInstallationWhenNewAppExitsImmediately()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadHost("exit");
        fixture.AddPayloadFile("engine/sing-box.exe", "engine");
        fixture.CreateArchive();

        var result = await fixture.RunAsync();

        Assert.NotEqual(0, result);
        Assert.Equal("old", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("recovered-with-log", File.ReadAllText(fixture.RelaunchMarker));
    }

    [Fact]
    public async Task UpdaterTerminatesAppThatNeverSignalsReadinessAndRestoresPreviousInstallation()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadHost("hang");
        fixture.AddPayloadFile("engine/sing-box.exe", "engine");
        fixture.CreateArchive();

        var result = await fixture.RunAsync();

        Assert.NotEqual(0, result);
        Assert.Equal("old", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("recovered-with-log", File.ReadAllText(fixture.RelaunchMarker));
    }

    [Fact]
    public async Task UpdaterRejectsUnsafeArchivePaths()
    {
        await using var fixture = new UpdaterFixture();
        fixture.AddOldHost("old");
        fixture.AddPayloadFile("engine/sing-box.exe", "engine");
        fixture.CreateUnsafeArchive("../outside.txt");

        var result = await fixture.RunAsync();

        Assert.NotEqual(0, result);
        Assert.Equal("old", fixture.ReadInstalledFile("update-test-mode.txt"));
        Assert.Equal("recovered-with-log", File.ReadAllText(fixture.RelaunchMarker));
    }

    private sealed class UpdaterFixture : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "Hummingbird-tests-" + Guid.NewGuid().ToString("N"));
        private readonly string payload;
        private readonly string install;
        private readonly string archive;
        private readonly string testRelaunchMarker;
        private int? updatedProcessId;

        public string RelaunchMarker { get; }

        public UpdaterFixture()
        {
            payload = Path.Combine(root, "payload");
            install = Path.Combine(root, "install");
            archive = Path.Combine(root, "update.zip");
            RelaunchMarker = Path.Combine(root, "relaunched.txt");
            testRelaunchMarker = Path.Combine(root, "updated.pid");
            Directory.CreateDirectory(payload);
            Directory.CreateDirectory(install);
        }

        public void AddOldFile(string relativePath, string content) =>
            Write(Path.Combine(install, relativePath), content);

        public void AddPayloadFile(string relativePath, string content) =>
            Write(Path.Combine(payload, relativePath), content);

        public void AddOldHost(string mode)
        {
            CopyHost(install);
            Write(Path.Combine(install, "update-test-mode.txt"), mode);
        }

        public void AddPayloadHost(string mode)
        {
            CopyHost(payload);
            Write(Path.Combine(payload, "update-test-mode.txt"), mode);
        }

        public void CreateArchive()
        {
            ZipFile.CreateFromDirectory(payload, archive, CompressionLevel.Fastest, includeBaseDirectory: false);
        }

        public void CreateUnsafeArchive(string unsafePath)
        {
            using var stream = File.Create(archive);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
            var entry = zip.CreateEntry(unsafePath);
            using var output = new StreamWriter(entry.Open());
            output.Write("unsafe");
        }

        public string ReadInstalledFile(string relativePath) =>
            File.ReadAllText(Path.Combine(install, relativePath));

        public async Task<int> RunAsync(string? expectedSha256 = null)
        {
            var script = UpdateService.ReadInstallerScript();
            var command = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var powershell = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(powershell)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-NoProfile", "-NonInteractive", "-EncodedCommand", command }
            };
            start.Environment["HUMMINGBIRD_UPDATE_ARCHIVE"] = archive;
            start.Environment["HUMMINGBIRD_UPDATE_INSTALL"] = install + Path.DirectorySeparatorChar;
            start.Environment["HUMMINGBIRD_UPDATE_SHA256"] = expectedSha256 ??
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(archive)));
            start.Environment["HUMMINGBIRD_UPDATE_PID"] = int.MaxValue.ToString();
            start.Environment["HUMMINGBIRD_TEST_RELAUNCH_MARKER"] = RelaunchMarker;
            start.Environment["HUMMINGBIRD_TEST_PID_FILE"] = testRelaunchMarker;
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start PowerShell.");
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var processFileDeadline = DateTime.UtcNow.AddSeconds(2);
            while (process.ExitCode != 0 && !File.Exists(RelaunchMarker) &&
                   DateTime.UtcNow < processFileDeadline)
                await Task.Delay(25);
            while (!File.Exists(testRelaunchMarker) && DateTime.UtcNow < processFileDeadline)
                await Task.Delay(25);
            if (File.Exists(testRelaunchMarker) &&
                int.TryParse(File.ReadAllText(testRelaunchMarker), out var processId))
                updatedProcessId = processId;
            if (process.ExitCode != 0 && File.Exists(RelaunchMarker))
            {
                _ = await standardOutput;
                _ = await standardError;
            }
            else if (process.ExitCode != 0)
            {
                throw new Xunit.Sdk.XunitException(
                    $"Updater failed ({process.ExitCode}). Output: {await standardOutput}\nError: {await standardError}");
            }
            return process.ExitCode;
        }

        public ValueTask DisposeAsync()
        {
            if (updatedProcessId is { } id)
            {
                try
                {
                    using var process = Process.GetProcessById(id);
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            if (Directory.Exists(root))
            {
                var deadline = DateTime.UtcNow.AddSeconds(3);
                while (true)
                {
                    try
                    {
                        Directory.Delete(root, recursive: true);
                        break;
                    }
                    catch (UnauthorizedAccessException) when (DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(100);
                    }
                    catch (IOException) when (DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(100);
                    }
                }
            }
            return ValueTask.CompletedTask;
        }

        private static void Write(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        private static void CopyHost(string destination)
        {
            var host = Path.Combine(AppContext.BaseDirectory, "UpdateTestHost");
            foreach (var file in Directory.GetFiles(host, "Hummingbird.*"))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }
}
