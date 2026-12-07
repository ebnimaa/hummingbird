param(
    [Parameter(Mandatory)]
    [string]$Archive,
    [Parameter(Mandatory)]
    [string]$InstallDirectory,
    [Parameter(Mandatory)]
    [string]$ExpectedSha256,
    [Parameter(Mandatory)]
    [int]$ProcessId,
    [switch]$NoRelaunch
)

$ErrorActionPreference = 'Stop'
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
    $actualHash = (Get-FileHash -LiteralPath $verifiedArchive -Algorithm SHA256).Hash
    if (!$ExpectedSha256.Equals($actualHash, [StringComparison]::OrdinalIgnoreCase)) {
        throw "The update archive changed after verification."
    }
    Expand-Archive -LiteralPath $verifiedArchive -DestinationPath $stage -Force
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
        $oldExecutable = Join-Path $install 'Hummingbird.exe'
        if (!$NoRelaunch -and (Test-Path -LiteralPath $oldExecutable)) {
            Start-Process -FilePath $oldExecutable -WorkingDirectory $install
        }
    }
    "Update failed: $failure" | Set-Content -LiteralPath $log -Encoding UTF8
    throw
} finally {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $verifiedArchive) {
        Remove-Item -LiteralPath $verifiedArchive -Force -ErrorAction SilentlyContinue
    }
}
