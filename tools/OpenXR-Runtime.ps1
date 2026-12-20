. (Join-Path $PSScriptRoot 'Paths.ps1')
# Runtime discovery and validation never load OpenXR or change its system default.
function Get-Grid2VrSystemRuntimeManifest {
    # PowerShell/launcher are x64; GRID 2 and its OpenXR loader are x86.
    $registry=[Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine,[Microsoft.Win32.RegistryView]::Registry32)
    try {
        $key=$registry.OpenSubKey('SOFTWARE\Khronos\OpenXR\1')
        try { if($key) { return $key.GetValue('ActiveRuntime') } } finally { if($key) { $key.Dispose() } }
    } finally { $registry.Dispose() }
}
function Get-Grid2VrDefaultRuntimeManifest {
    # Honor the loader's process-local override before the 32-bit system setting.
    $path=$env:XR_RUNTIME_JSON
    if([string]::IsNullOrWhiteSpace($path)) { $path=Get-Grid2VrSystemRuntimeManifest }
    if([string]::IsNullOrWhiteSpace($path)) {
        throw 'No default 32-bit OpenXR runtime is configured. Make your headset software the active OpenXR runtime, or choose VDXR or SteamVR.'
    }
    return [Environment]::ExpandEnvironmentVariables($path.Trim())
}
function Get-Grid2VrSteamRoots {
    # A stale per-user SteamPath must not hide the machine installation.
    try { Get-Grid2SteamRoot } catch [ArgumentException] { } # Invalid SteamPath.
    Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -Name InstallPath -ErrorAction SilentlyContinue
    Join-Path ${env:ProgramFiles(x86)} 'Steam'
}
function Get-Grid2VrSteamCandidates {
    # OpenVR records runtime directories independently of the Steam client and game.
    $name='steamxr_win32.json'
    try {
        $paths=Join-Path $env:LOCALAPPDATA 'openvr\openvrpaths.vrpath'
        if([IO.File]::Exists($paths) -and ([IO.FileInfo]$paths).Length -le 1MB) {
            $openvr=[IO.File]::ReadAllText($paths) | ConvertFrom-Json -Depth 8 -ErrorAction Stop
            foreach($directory in $openvr.runtime) {
                if($directory -is [string] -and $directory -match '^[a-z]:[\\/]') { [IO.Path]::Combine($directory,$name) }
            }
        }
    } catch { } # Optional registration can be stale or incomplete during a SteamVR update.
    $active=try { Get-Grid2VrSystemRuntimeManifest } catch { $null }
    if($active -is [string] -and [IO.Path]::GetFileName($active) -eq $name) { [Environment]::ExpandEnvironmentVariables($active) }
    foreach($steam in (Get-Grid2VrSteamRoots | Select-Object -Unique)) {
        if($steam -notmatch '^[a-z]:[\\/]') { continue }
        [IO.Path]::Combine($steam,'steamapps\common\SteamVR',$name)
        $vdf=[IO.Path]::Combine($steam,'steamapps\libraryfolders.vdf')
        try {
            if(![IO.File]::Exists($vdf) -or ([IO.FileInfo]$vdf).Length -gt 1MB) { continue }
            $text=[IO.File]::ReadAllText($vdf)
        } catch { continue }
        foreach($match in [regex]::Matches($text,'"path"\s*"([^"]+)"')) {
            $library=$match.Groups[1].Value.Replace('\\','\')
            if($library -match '^[a-z]:[\\/]') { [IO.Path]::Combine($library,'steamapps\common\SteamVR',$name) }
        }
    }
}
function Get-Grid2VrRuntimeManifest {
    param([ValidateSet('VDXR','SteamVR','Default')][string]$Runtime='VDXR')
    if($Runtime -eq 'Default') { return Get-Grid2VrDefaultRuntimeManifest }
    if($Runtime -eq 'VDXR') { return Join-Path $env:ProgramFiles 'Virtual Desktop Streamer\OpenXR\virtualdesktop-openxr-32.json' }
    $invalid=$false
    foreach($path in (Get-Grid2VrSteamCandidates | Select-Object -Unique)) {
        if($path -notmatch '^[a-z]:[\\/]' -or ![IO.File]::Exists($path)) { continue }
        try { return (Resolve-Grid2VrRuntime $path).manifest } catch { $invalid=$true }
    }
    if($invalid) { throw 'SteamVR was found but its 32-bit OpenXR runtime failed validation. Verify SteamVR files in Steam, start SteamVR and retry.' }
    throw 'Could not find the SteamVR 32-bit OpenXR runtime (steamxr_win32.json). Install or verify SteamVR in Steam, start it once and retry.'
}
function Resolve-Grid2VrRuntime {
    param([Parameter(Mandatory)][string]$ManifestPath,[switch]$DefaultRuntime)
    if(![IO.Path]::IsPathFullyQualified($ManifestPath)) { throw 'An absolute OpenXR manifest path is required.' }
    $path=[IO.Path]::GetFullPath($ManifestPath)
    $kind=switch([IO.Path]::GetFileName($path)) {
        'virtualdesktop-openxr-32.json' { 'VDXR' }
        'steamxr_win32.json' { 'SteamVR' }
        default {
            if(!$DefaultRuntime -or [IO.Path]::GetExtension($path) -ine '.json') { throw 'Choose VDXR, SteamVR or Default OpenXR with a .json runtime manifest.' }
            'Default'
        }
    }
    $file=Get-Item -LiteralPath $path -ErrorAction Stop
    if($file.PSIsContainer -or $file.Length -gt 64KB -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid runtime manifest file.' }
    $manifest=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if($manifest.file_format_version -ne '1.0.0' -or !$manifest.runtime.library_path) { throw 'Invalid OpenXR runtime manifest.' }
    $library=$manifest.runtime.library_path
    if(![IO.Path]::IsPathRooted($library)) { $library=Join-Path $file.DirectoryName $library }
    $library=[IO.Path]::GetFullPath($library)
    $dll=Get-Item -LiteralPath $library -ErrorAction Stop
    if($dll.PSIsContainer -or ($dll.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid runtime library file.' }
    $reader=[IO.BinaryReader]::new([IO.File]::OpenRead($library))
    try {
        if($reader.BaseStream.Length -lt 64 -or $reader.ReadUInt16() -ne 0x5a4d) { throw 'Runtime library is not a PE image.' }
        $reader.BaseStream.Position=0x3c
        $pe=$reader.ReadUInt32()
        if($pe -lt 64 -or $pe -gt $reader.BaseStream.Length-26) { throw 'Invalid runtime PE header.' }
        $reader.BaseStream.Position=$pe
        if($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x14c) { throw 'GRID 2 requires a 32-bit (x86) OpenXR runtime library.' }
        $reader.BaseStream.Position=$pe+24
        if($reader.ReadUInt16() -ne 0x10b) { throw 'GRID 2 requires a 32-bit (PE32) OpenXR runtime library.' }
    } finally { $reader.Dispose() }
    [pscustomobject]@{name=$kind;selection=$(if($DefaultRuntime){'Default'}else{$kind});manifest=$path;library=$library;architecture='x86';theaterSuppression=($kind -eq 'SteamVR')}
}
