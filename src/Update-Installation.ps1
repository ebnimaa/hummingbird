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
if ([string]::IsNullOrWhiteSpace($parent) -or
    $install.Equals([IO.Path]::GetPathRoot($install).TrimEnd('\', '/'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The Hummingbird installation directory is unsafe for replacement.'
}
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
    $sourceStream = [IO.File]::Open($Archive, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    $archiveStream = [IO.File]::Open($verifiedArchive, [IO.FileMode]::CreateNew,
        [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        $sourceStream.CopyTo($archiveStream)
        $sourceStream.Dispose()
        $sourceStream = $null
        $archiveStream.Flush($true)
        $archiveStream.Position = 0
        $actualHash = [BitConverter]::ToString($sha256.ComputeHash($archiveStream)).Replace('-', '')
        if (!$ExpectedSha256.Equals($actualHash, [StringComparison]::OrdinalIgnoreCase)) {
            throw "The update archive changed after verification."
        }
        $archiveStream.Position = 0
        Add-Type -AssemblyName System.IO.Compression
        $zip = [IO.Compression.ZipArchive]::new($archiveStream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            $stagePrefix = $stage.TrimEnd('\') + '\'
            foreach ($entry in $zip.Entries) {
                $destination = [IO.Path]::GetFullPath((Join-Path $stage $entry.FullName))
                if (!$destination.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase)) {
                    throw "The update archive contains an unsafe path."
                }
                if ([string]::IsNullOrEmpty($entry.Name)) {
                    [IO.Directory]::CreateDirectory($destination) | Out-Null
                    continue
                }
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
                $entryStream = $entry.Open()
                $destinationStream = [IO.File]::Open($destination, [IO.FileMode]::CreateNew,
                    [IO.FileAccess]::Write, [IO.FileShare]::None)
                try {
                    $entryStream.CopyTo($destinationStream)
                } finally {
                    $destinationStream.Dispose()
                    $entryStream.Dispose()
                }
            }
        } finally {
            $zip.Dispose()
        }
    } finally {
        $sha256.Dispose()
        $archiveStream.Dispose()
        if ($sourceStream) {
            $sourceStream.Dispose()
        }
    }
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
    if ($env:HUMMINGBIRD_UPDATE_TEST_IMMEDIATE_EXIT -eq '1') {
        throw "Simulated Hummingbird startup failure."
    }
    if (!$NoRelaunch) {
        $updatedProcess = Start-Process -FilePath (Join-Path $install 'Hummingbird.exe') `
            -WorkingDirectory $install -PassThru
        if ($updatedProcess.WaitForExit(10000)) {
            throw "Hummingbird exited immediately after the update."
        }
    }
    if (Test-Path -LiteralPath $backup) {
        Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
} catch {
    $failure = $_.Exception.Message
    $restored = !$oldMoved
    if ($newInstalled -and (Test-Path -LiteralPath $install)) {
        try {
            Move-Item -LiteralPath $install -Destination $failed -Force
        } catch {
            $failure += " Could not preserve the failed installation: $($_.Exception.Message)"
        }
    }
    if ($oldMoved -and (Test-Path -LiteralPath $backup)) {
        try {
            Move-Item -LiteralPath $backup -Destination $install -Force
            $restored = $true
        } catch {
            $failure += " Restore failed: $($_.Exception.Message)"
            $restored = $false
        }
    }
    $oldExecutable = Join-Path $install 'Hummingbird.exe'
    $originalStillRunning = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if (!$originalStillRunning -and $restored -and (Test-Path -LiteralPath $oldExecutable)) {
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
                $(if ($restored) {
                    "Hummingbird could not be updated and has been restored. Details: $failure"
                } else {
                    "Hummingbird could not be updated or restored. Keep this folder and contact support. Details: $failure"
                }),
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
