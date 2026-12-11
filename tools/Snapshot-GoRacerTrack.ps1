<#
Copies the GoRacer files a track conversion reads into a new, pinned source snapshot and
writes the converter's source pins (tools/track-converter/<pins>.json).

GoRacer is the author's own game. Only GoRacer's own exports are
read: TrackData, the runtime and art GLBs, the track's textures and the road report.
Never point this at DiRT2VR build output, which contains Codemasters files.

  tools/Snapshot-GoRacerTrack.ps1 -GoRacer <GoRacer folder> -Track LjubljanaCity `
      -Out artifacts/goracer-sources/ljubljana-city/source-01 -Pins tools/track-converter/ljubljana-city-sources.json

-AddedTextures <folder>: PNGs made for the conversion (not GoRacer's; for Ljubljana City the landmark
textures TrinityDot made, artifacts/goracer-textures/trinitydot) are copied next to the track's textures,
pinned, and listed under AddedTextures. A name GoRacer already uses is refused.
#>
param(
    [Parameter(Mandatory)][string]$GoRacer,
    [Parameter(Mandatory)][ValidateSet('LjubljanaCity','SpillwayNine','SpillwayNineReverse','SpillwayNineSnow')][string]$Track,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$Pins,
    [string]$Route = 'route_0',
    [string]$AddedTextures
)
$ErrorActionPreference = 'Stop'
$GoRacer = (Resolve-Path -LiteralPath $GoRacer).Path
if (Test-Path -LiteralPath $Out) { throw "Snapshot folder must be new: $Out" }

# Relative to the GoRacer root; kept as-is in the snapshot so either root can be converted.
$relative = @(
    "Content/TrackData/$Track.track.json",
    "Artifacts/$Track/road/road-report.json"
)
if ($Track -eq 'LjubljanaCity') {
    $relative += "Content/TrackData/$Track.manifest.json","Content/TrackData/$Track.art.json","Content/TrackData/Surfaces/$Track.surface.png"
}
foreach ($name in 'Driveable', 'Terrain', 'Barriers', 'Environment') {
    $relative += "Content/SourceArt/GLB/Tracks/$Track/Runtime/SM_${Track}_$name.glb"
}
if ($Track -in 'SpillwayNine', 'SpillwayNineReverse') {
    foreach ($set in 'night', 'day_alt') {
        $relative += "Content/SourceArt/GLB/Tracks/$Track/Runtime/SM_${Track}_Environment_$set.glb"
    }
}
$relative += Get-ChildItem -LiteralPath (Join-Path $GoRacer "Content/SourceArt/GLB/Tracks/$Track/Art") -Filter *.glb -File |
    ForEach-Object { "Content/SourceArt/GLB/Tracks/$Track/Art/$($_.Name)" }
$relative += Get-ChildItem -LiteralPath (Join-Path $GoRacer "Content/SourceArt/$Track/Textures") -File |
    Where-Object { $_.Extension -in '.png', '.json' } | ForEach-Object { "Content/SourceArt/$Track/Textures/$($_.Name)" }

$added = @{}
if ($AddedTextures) {
    foreach ($file in Get-ChildItem -LiteralPath $AddedTextures -Filter *.png -File) {
        $path = "Content/SourceArt/$Track/Textures/$($file.Name)"
        if ($relative -contains $path) { throw "Added texture $($file.Name) would replace a GoRacer texture." }
        $relative += $path; $added[$path] = $file.FullName
    }
}

$files = foreach ($path in $relative | Sort-Object -Unique) {
    $source = if ($added.ContainsKey($path)) { $added[$path] } else { Join-Path $GoRacer $path }
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing GoRacer file: $path" }
    if ((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked file: $path" }
    $target = Join-Path $Out $path
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target
    $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    if ($hash -ne (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash) { throw "Copy changed: $path" }
    [ordered]@{ Path = $path; Sha256 = $hash }
}

$commit = if ($Track -eq 'LjubljanaCity') {
    (& git -C $GoRacer log -1 --format=%H -- "Content/TrackData/$Track.track.json" "Content/SourceArt/GLB/Tracks/$Track" "Content/SourceArt/$Track/Textures") 2>$null
}
$manifest = [ordered]@{ Schema = 1; Track = $Track; Layout = $Route; GoRacerCommit = "$commit"; AddedTextures = @($added.Keys | Sort-Object); Files = @($files) }
$json = $manifest | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path (Get-Location) $Pins), $json + "`n", [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath $Pins -Destination (Join-Path $Out 'pins.json')
$bytes = ($files | ForEach-Object { (Get-Item -LiteralPath (Join-Path $Out $_.Path)).Length } | Measure-Object -Sum).Sum
"Snapshot $Track ($($files.Count) files, $([math]::Round($bytes / 1MB, 1)) MB) at GoRacer $commit -> $Out"
