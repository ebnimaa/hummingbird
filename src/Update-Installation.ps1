param()

$ErrorActionPreference = 'Stop'
$Archive = $env:HUMMINGBIRD_UPDATE_ARCHIVE
$InstallDirectory = $env:HUMMINGBIRD_UPDATE_INSTALL
$ExpectedSha256 = $env:HUMMINGBIRD_UPDATE_SHA256
$ProcessId = [int]::Parse($env:HUMMINGBIRD_UPDATE_PID, [Globalization.CultureInfo]::InvariantCulture)
if ([string]::IsNullOrWhiteSpace($Archive) -or [string]::IsNullOrWhiteSpace($InstallDirectory) -or
    $ExpectedSha256 -notmatch '^[0-9a-fA-F]{64}$') {
    throw 'Required update parameters are missing.'
}
$installRoot = [IO.Path]::GetPathRoot($InstallDirectory)
$install = [IO.Path]::GetFullPath($InstallDirectory)
$root = [IO.Path]::GetPathRoot($install)
if (![string]::IsNullOrWhiteSpace($root) -and
    !$install.Equals($root, [StringComparison]::OrdinalIgnoreCase)) {
    $install = $install.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}
$parent = [IO.Path]::GetDirectoryName($install)
$token = [guid]::NewGuid().ToString('N')
$stage = $null
$backup = $null
$failed = $null
$oldMoved = $false
$newInstalled = $false
$safeInstall = $false
$log = Join-Path ([IO.Path]::GetTempPath()) 'Hummingbird-update.log'
$verifiedArchive = Join-Path ([IO.Path]::GetTempPath()) ("Hummingbird-verified-" + $token + ".zip")
$readyFile = $null
$updatedProcess = $null

try {
    if ([string]::IsNullOrWhiteSpace($parent) -or
        $install.TrimEnd('\').Equals($installRoot.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The Hummingbird installation directory is unsafe for replacement.'
    }
    $safeInstall = $true
    $stage = Join-Path $parent ("Hummingbird-update-" + $token)
    $backup = Join-Path $parent ("Hummingbird-backup-" + $token)
    $failed = Join-Path $parent ("Hummingbird-failed-" + $token)
    $readyFile = Join-Path $parent ("Hummingbird-ready-" + $token + ".txt")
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
    $previousReady = $env:HUMMINGBIRD_UPDATE_READY_FILE
    try {
        $env:HUMMINGBIRD_UPDATE_READY_FILE = $readyFile
        $updatedProcess = Start-Process -FilePath (Join-Path $install 'Hummingbird.exe') `
            -WorkingDirectory $install -PassThru
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        while ([DateTime]::UtcNow -lt $deadline) {
            if ($updatedProcess.HasExited) {
                throw "Hummingbird exited during startup after the update."
            }
            if (Test-Path -LiteralPath $readyFile -PathType Leaf) {
                break
            }
            Start-Sleep -Milliseconds 100
        }
        if (!(Test-Path -LiteralPath $readyFile -PathType Leaf)) {
            throw "Hummingbird did not finish startup after the update."
        }
    } finally {
        $env:HUMMINGBIRD_UPDATE_READY_FILE = $previousReady
    }
    if (Test-Path -LiteralPath $backup) {
        Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
} catch {
    $failure = $_.Exception.Message
    $restored = !$oldMoved
    if ($updatedProcess -and !$updatedProcess.HasExited) {
        try {
            Stop-Process -Id $updatedProcess.Id -Force -ErrorAction Stop
            $updatedProcess.WaitForExit(10000) | Out-Null
        } catch {
            $failure += " Could not stop the failed update process: $($_.Exception.Message)"
        }
    }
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
    "Update failed: $failure" | Set-Content -LiteralPath $log -Encoding UTF8
    if ($safeInstall -and !$originalStillRunning -and $restored -and (Test-Path -LiteralPath $oldExecutable)) {
        Start-Process -FilePath $oldExecutable -WorkingDirectory $install
    }
    throw
} finally {
    if ($stage -and (Test-Path -LiteralPath $stage)) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $verifiedArchive) {
        Remove-Item -LiteralPath $verifiedArchive -Force -ErrorAction SilentlyContinue
    }
    if ($readyFile -and (Test-Path -LiteralPath $readyFile)) {
        Remove-Item -LiteralPath $readyFile -Force -ErrorAction SilentlyContinue
    }
}
