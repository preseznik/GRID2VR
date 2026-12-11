# Resolve the latest published Experimental from this checkout's release records.
# Never substitute a development proxy when a release package is missing.
param([switch]$Build)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$catalog = Get-Content -LiteralPath (Join-Path $root 'tools/data/released-installers.json') -Raw | ConvertFrom-Json
$versions = foreach ($entry in $catalog) {
    if ($entry.experimental -and $entry.name -match '^GRID2VR-(\d+\.\d+\.\d+)-Setup\.exe$') {
        [version]$Matches[1]
    }
}
$version = ($versions | Sort-Object -Descending | Select-Object -First 1).ToString()
$packages = Get-ChildItem -LiteralPath (Join-Path $root 'artifacts/packages') -Directory -Filter "$version-Experimental-*" |
    Sort-Object Name -Descending
foreach ($package in $packages) {
    $receipt = Join-Path $package.FullName 'publish-receipt.json'
    if (!(Test-Path -LiteralPath $receipt)) { continue }
    $release = Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
    if (!$release.published -or $release.tag -ne "v$version") { continue }
    $zip = Join-Path $package.FullName "GRID2VR-$version.zip"
    $asset = $release.assets | Where-Object name -EQ "GRID2VR-$version.zip"
    if ((Get-FileHash -LiteralPath $zip).Hash -ne $asset.sha256) { throw "Experimental archive changed: $zip" }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $stream = $archive.GetEntry('GRID2VR/payload/d3d11.dll').Open()
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
    } finally { $archive.Dispose() }
    $proxy = Join-Path $package.FullName 'stage/GRID2VR/payload/d3d11.dll'
    if ((Get-FileHash -LiteralPath $proxy).Hash -ne $hash) { throw "Experimental renderer changed: $proxy" }
    if ($Build) {
        $out = Join-Path $root 'build/spillway-launcher'
        $revision = git -C $root rev-parse --short=12 HEAD
        if ($LASTEXITCODE) { throw 'Cannot identify the lab source revision.' }
        $utc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        & dotnet build (Join-Path $root 'launcher/GRID2VR.csproj') -c Release -m:1 -o $out --nologo -p:NuGetAudit=false `
            "-p:Version=$version" -p:ReleaseChannel=Experimental "-p:BuildUtc=$utc" "-p:BuildRevision=$revision-spillway" -p:ExperimentalLab=true
        if ($LASTEXITCODE) { throw 'Spillway launcher build failed.' }
        $exe = Get-Item -LiteralPath (Join-Path $out 'GRID2VR.exe')
        if ($exe.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw 'Experimental version mismatch.' }
    }
    return [pscustomobject]@{ Version=$version; Proxy=$proxy; Sha256=$hash }
}
throw "No published GRID2VR $version Experimental package found under artifacts/packages."
