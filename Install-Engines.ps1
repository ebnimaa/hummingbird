param(
    [string]$Destination = $PSScriptRoot,
    [string]$ArchiveDirectory
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$engines = @(
    @{
        Name = 'sing-box'
        Url = 'https://github.com/SagerNet/sing-box/releases/download/v1.13.14/sing-box-1.13.14-windows-amd64.zip'
        Hash = 'F580782C6DD10F7691C66CEA1D7C421813C5FBF7E305D1EE7CE0C3A40D196341'
        Folder = 'sing-box-1.13.14-windows-amd64'
        Target = 'engine'
        Files = @('sing-box.exe','libcronet.dll','LICENSE')
    },
    @{
        Name = 'Xray'
        Url = 'https://github.com/XTLS/Xray-core/releases/download/v26.7.11/Xray-windows-64.zip'
        Hash = 'AF801B62C4D41D248D3DB8016D4C6E2A7CCFB7ED443E3738AEB6F9E062321512'
        Folder = '.'
        Target = 'engine\xray'
        Files = @('xray.exe','LICENSE')
    }
)

$temporary = Join-Path ([IO.Path]::GetTempPath()) ('Hummingbird-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary | Out-Null
try {
    foreach ($engine in $engines) {
        $fileName = [IO.Path]::GetFileName($engine.Url)
        $archive = Join-Path $temporary $fileName
        if ($ArchiveDirectory) {
            Copy-Item -LiteralPath (Join-Path $ArchiveDirectory $fileName) -Destination $archive
        } else {
            Write-Host "Downloading $($engine.Name)..."
            Invoke-WebRequest -Uri $engine.Url -UseBasicParsing -OutFile $archive -TimeoutSec 120
        }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $engine.Hash) {
            throw "SHA-256 mismatch for $($engine.Name)."
        }
        $extracted = Join-Path $temporary $engine.Name
        Expand-Archive -LiteralPath $archive -DestinationPath $extracted
        $target = Join-Path $Destination $engine.Target
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        foreach ($name in $engine.Files) {
            Copy-Item -LiteralPath (Join-Path (Join-Path $extracted $engine.Folder) $name) -Destination $target -Force
        }
    }
    Write-Host 'Engines installed. Open Hummingbird.exe to get started.'
} finally {
    $resolved = [IO.Path]::GetFullPath($temporary)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        [IO.Path]::GetFileName($resolved) -match '^Hummingbird-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction SilentlyContinue
    }
}
