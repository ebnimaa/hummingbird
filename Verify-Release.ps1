param(
    [Parameter(Mandatory)]
    [string]$Directory,
    [string]$ExpectedVersion,
    [switch]$RequireSignature
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Directory).Path
$expected = @(
    'Hummingbird.exe',
    'LICENSE',
    'THIRD-PARTY-NOTICES.md',
    'engine/sing-box.exe',
    'engine/libcronet.dll',
    'engine/LICENSE',
    'engine/GPL-3.0.txt',
    'engine/LICENSE-Cronet.txt',
    'engine/xray/xray.exe',
    'engine/xray/LICENSE',
    'engine/wgcf/wgcf.exe',
    'engine/wgcf/LICENSE'
)
$actual = Get-ChildItem -LiteralPath $root -File -Recurse -Force | ForEach-Object {
    $rootPrefix = $root.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $_.FullName.Substring($rootPrefix.Length).Replace('\', '/')
}
if (Compare-Object ($expected | Sort-Object) ($actual | Sort-Object)) {
    throw 'Release contents do not match the approved package manifest.'
}

$executable = Join-Path $root 'Hummingbird.exe'
$fileVersion = (Get-Item -LiteralPath $executable).VersionInfo.FileVersion
if ($ExpectedVersion -and $fileVersion -notmatch "^$([regex]::Escape($ExpectedVersion))(\.0)?$") {
    throw "Hummingbird.exe version $fileVersion does not match expected version $ExpectedVersion."
}

$signature = Get-AuthenticodeSignature -LiteralPath $executable
if ($signature.Status -ne 'Valid') {
    if ($RequireSignature) {
        throw "Hummingbird.exe does not have a valid Authenticode signature: $($signature.Status)."
    }
    Write-Warning "Hummingbird.exe is unsigned ($($signature.Status)); this beta must be distributed with that limitation disclosed."
} else {
    Write-Host "Authenticode signature is valid ($($signature.SignerCertificate.Subject))."
}

Write-Host "Verified release package version $fileVersion with $($actual.Count) files."
