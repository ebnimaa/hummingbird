param()

$ErrorActionPreference = 'Stop'
$Archive = $env:HUMMINGBIRD_UPDATE_ARCHIVE
$InstallDirectory = $env:HUMMINGBIRD_UPDATE_INSTALL
$ExpectedSha256 = $env:HUMMINGBIRD_UPDATE_SHA256
$ProcessId = [int]::Parse($env:HUMMINGBIRD_UPDATE_PID, [Globalization.CultureInfo]::InvariantCulture)
$RelaunchMarker = $env:HUMMINGBIRD_UPDATE_RELAUNCH_MARKER
$NoRelaunch = $env:HUMMINGBIRD_UPDATE_NO_RELAUNCH -eq '1' -or ![string]::IsNullOrWhiteSpace($RelaunchMarker)
if ([string]::IsNullOrWhiteSpace($Archive) -or [string]::IsNullOrWhiteSpace($InstallDirectory) -or
    $ExpectedSha256 -notmatch '^[0-9a-fA-F]{64}$') {
    throw 'Required update parameters are missing.'
}
$install = [IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\', '/')
$parent = [IO.Path]::GetDirectoryName($install)
$token = [guid]::NewGuid().ToString('N')
$stage = Join-Path $parent ("Hummingbird-update-" + $token)
$backup = Join-Path $parent ("Hummingbird-backup-" + $token)
$failed = Join-Path $parent ("Hummingbird-failed-" + $token)
$oldMoved = $false
$newInstalled = $false
$log = Join-Path ([IO.Path]::GetTempPath()) 'Hummingbird-update.log'
$verifiedArchive = Join-Path ([IO.Path]::GetTempPath()) ("Hummingbird-verified-" + $token + ".zip")

try {
    $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if ($process -and !$process.WaitForExit(60000)) {
        throw "Hummingbird did not exit in time."
    }

    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Copy-Item -LiteralPath $Archive -Destination $verifiedArchive
    $archiveStream = [IO.File]::OpenRead($verifiedArchive)
    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        $actualHash = [BitConverter]::ToString($sha256.ComputeHash($archiveStream)).Replace('-', '')
    } finally {
        $sha256.Dispose()
        $archiveStream.Dispose()
    }
    if (!$ExpectedSha256.Equals($actualHash, [StringComparison]::OrdinalIgnoreCase)) {
        throw "The update archive changed after verification."
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($verifiedArchive, $stage)
    if (!(Test-Path -LiteralPath (Join-Path $stage 'Hummingbird.exe') -PathType Leaf)) {
        throw "The verified update does not contain Hummingbird.exe."
    }
    if (!(Test-Path -LiteralPath (Join-Path $stage 'engine/sing-box.exe') -PathType Leaf)) {
        throw "The verified update does not contain the sing-box engine."
    }

    Move-Item -LiteralPath $install -Destination $backup
    $oldMoved = $true
    Move-Item -LiteralPath $stage -Destination $install
    $newInstalled = $true
    if (!$NoRelaunch) {
        Start-Process -FilePath (Join-Path $install 'Hummingbird.exe') -WorkingDirectory $install
    }
    Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
} catch {
    $failure = $_.Exception.Message
    if ($newInstalled -and (Test-Path -LiteralPath $install)) {
        Move-Item -LiteralPath $install -Destination $failed -Force
    }
    if ($oldMoved -and (Test-Path -LiteralPath $backup)) {
        Move-Item -LiteralPath $backup -Destination $install -Force
    }
    $oldExecutable = Join-Path $install 'Hummingbird.exe'
    if (Test-Path -LiteralPath $oldExecutable) {
        if (![string]::IsNullOrWhiteSpace($RelaunchMarker)) {
            "relaunched" | Set-Content -LiteralPath $RelaunchMarker -Encoding ASCII
        } elseif (!$NoRelaunch) {
            Start-Process -FilePath $oldExecutable -WorkingDirectory $install
        }
    }
    "Update failed: $failure" | Set-Content -LiteralPath $log -Encoding UTF8
    if (!$NoRelaunch -and $env:HUMMINGBIRD_UPDATE_NO_NOTIFICATION -ne '1') {
        try {
            Add-Type -AssemblyName System.Windows.Forms
            [Windows.Forms.MessageBox]::Show(
                "Hummingbird could not be updated and has been restored. Details: $failure",
                'Hummingbird update failed',
                [Windows.Forms.MessageBoxButtons]::OK,
                [Windows.Forms.MessageBoxIcon]::Warning) | Out-Null
        } catch {
            # Relaunch and the log preserve recovery if the notification API is unavailable.
        }
    }
    throw
} finally {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $verifiedArchive) {
        Remove-Item -LiteralPath $verifiedArchive -Force -ErrorAction SilentlyContinue
    }
}
