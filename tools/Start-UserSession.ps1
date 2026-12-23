param(
    [ValidateSet('VR','Desktop')][string]$Mode='VR',
    [ValidateSet('Practice','Race','Normal','Online')][string]$LaunchMode='Practice',
    [ValidateSet('VDXR','SteamVR','Default')][string]$XrRuntime='VDXR',
    [string]$Car='pag',
    [string]$Track='p2p/okutama/route_1',
    [ValidateRange(1,20)][int]$Laps=1,
    # Time of day for selected Practice/Race sessions; session_config.py checks the location ships it.
    [ValidateSet('day','day_alt','night','night_alt')][string]$Lighting='day',
    [ValidateRange(1,7)][int]$Opponents=7,
    [ValidateSet('same','mixed','class')][string]$OpponentCars='same',
    [ValidateRange(50,300)][int]$RenderScale=100,
    [int]$VrRenderScale=0,
    [ValidateRange(10,100)][int]$VrFieldOfView=100,
    [ValidateSet('All','Vertical')][string]$VrFieldOfViewCrop='All',
    [ValidateSet(25,50,75,100,125,150,175,200)][int]$HeadsetScale=100,
    [switch]$VrMirrorBorderless,
    [ValidateSet(0,1)][int]$DesktopBorderless=1,
    [ValidateSet(0,1)][int]$DesktopVSync=1,
    [ValidateSet('off','2xmsaa','4xmsaa','8xmsaa')][string]$DesktopMsaa='off',
    [ValidateSet('off','2xmsaa','4xmsaa','8xmsaa')][string]$VrMsaa='off',
    [ValidateSet('medium','high','ultra')][string]$TreeDetail='ultra',
    [ValidateSet('medium','high','ultra')][string]$ObjectDetail='ultra',
    [ValidateSet('off','low','medium','high','ultra')][string]$CrowdDetail='ultra',
    [ValidateSet('off','low','high','ultra')][string]$TextureFiltering='ultra',
    [ValidateLength(0,4096)][string]$GraphicsQualityBase64='',
    [int]$RecenterKey=121,
    [int]$RecenterModifiers=0,
    [switch]$RecenterTilt,
    [string]$RecenterDeviceBase64="",
    [switch]$PreviewVrFixes,
    [switch]$SkipIntro,
    [switch]$DiagnosticLogging,
    [switch]$ChaseCameraObserver,
    [ValidateSet(0,1)][int]$ChaseFreeLook=0,
    [ValidateSet(0,1)][int]$ChaseKeepAngle=0,
    [ValidateSet('left','right','always')][string]$ChaseMouseMode='right',
    [ValidateRange(180,1000)][ValidateScript({ $_ % 10 -eq 0 })][int]$ChaseMaxZoomOut=180,
    [ValidateRange(25,300)][int]$ChaseMouseSensitivity=100,
    [ValidateRange(25,300)][int]$ChaseStickSensitivity=100,
    [ValidateSet(0,1)][int]$ChaseInvertVertical=0,
    [ValidateSet(0,1)][int]$ChaseHorizontalOnly=0,
    [string]$DrivingControls='',
    [ValidatePattern('^$|^\d{1,3},\d{1,3},\d{1,3}$')][string]$ForceFeedback='',
    # Controller rumble: strength (100-400), engine and braking (0-100) percent.
    [ValidatePattern('^$|^\d{3},\d{1,3},\d{1,3}$')][string]$Rumble='',
    [string]$DeviceClaim='',
    [ValidateSet('Off','HeadOnly','HideDriver')][string]$CockpitS2000='Off',
    [ValidateSet('Off','HeadOnly','HideDriver')][string]$CockpitMode='Off',
    [ValidateSet(0,1)][int]$DesktopSeatPosition=0,
    [ValidateRange(-30,30)][int]$DesktopCockpitFov=0,
    [switch]$NativeCockpitExposure,
    [switch]$NativeImpactEffect,
    [switch]$HideLensDust,
    [switch]$RearMirrors,
    [Alias('FocusCockpit')][ValidateSet('Off','Observe','Replace')][string]$CockpitTextures='Off',
    [ValidateRange(1.0,20.0)][ValidateScript({ $_ * 2 -eq [decimal]::Truncate($_ * 2) })][decimal]$HudDistance=1,
    [ValidateSet(0,1)][int]$HudFollowView=0,
    # Size (%), height and sideways (degrees) of the VR HUD; empty is 100,0,0.
    [ValidatePattern('^$|^\d{2,3},-?\d{1,2},-?\d{1,2}$')][string]$HudPlacement='',
    # The player's wheel rotation in degrees, lock to lock, for the cockpit wheel; 0 leaves the game's 90 degrees each way.
    [ValidateScript({ $_ -eq 0 -or ($_ -ge 180 -and $_ -le 2520) })][int]$WheelRotation=0,
    [ValidateSet(0,1)][int]$VrReplayCameras=1,
    [ValidateSet(0,1)][int]$VrGarageMenus=1,
    [switch]$NativeLeftEye,
    [switch]$SponsorDepthBias,
    [switch]$CockpitDepthPrecision,
    [ValidateRange(0,31)][int]$HudHiddenElements=1,
    [switch]$PerformanceDisplay,
    [ValidateSet(0,1)][int]$PerformanceFollowView=1,
    [switch]$FlickerDiagnostic,
    [switch]$HeadsetVisibilityCandidate,
    [string]$DiagnosticProxy='',
    [ValidateLength(0,16384)][string]$XrLayerBypassBase64='',
    [switch]$Preflight
)
$ErrorActionPreference='Stop'
# Online is Normal (native menus) without the session wheel preset, which GRID 2's
# race-start check rejects (ProJict 1d47bf5c).
$nativeMenus=$LaunchMode -in @('Normal','Online')
if($GraphicsQualityBase64.Length -gt 4096) { throw 'Graphics quality transport is too large.' }
if($ChaseCameraObserver -and $ChaseFreeLook) { throw 'Chase-camera controls and the passive observer cannot run together.' }
. (Join-Path $PSScriptRoot 'Chase-Camera.ps1')
$chase=Get-Grid2ChaseConfiguration -ChaseFreeLook $ChaseFreeLook -ChaseKeepAngle $ChaseKeepAngle -ChaseMouseMode $ChaseMouseMode -ChaseMaxZoomOut $ChaseMaxZoomOut -ChaseMouseSensitivity $ChaseMouseSensitivity -ChaseStickSensitivity $ChaseStickSensitivity -ChaseInvertVertical $ChaseInvertVertical -ChaseHorizontalOnly $ChaseHorizontalOnly
if($VrMirrorBorderless -and $Mode -ne 'VR') { throw 'Borderless VR mirror requires a VR launch.' }
if($ChaseCameraObserver -and ($Mode -ne 'Desktop' -or !$DiagnosticProxy)) { throw 'Chase observation requires Desktop and an explicit diagnostic proxy; camera writes are unavailable.' }
$desktopCockpit=$Mode -eq 'Desktop' -and ($DesktopSeatPosition -or $DesktopCockpitFov)
if(($DesktopSeatPosition -or $DesktopCockpitFov) -and ($Mode -ne 'Desktop' -or $CockpitMode -eq 'Off')) { throw 'Desktop seat/FOV requires Desktop mode and a cockpit camera.' }
if($CockpitMode -ne 'Off' -and (($Mode -ne 'VR' -and !$desktopCockpit) -or $CockpitS2000 -ne 'Off')) { throw 'Cockpit mode requires VR or explicit Desktop seat/FOV and cannot be combined with the legacy S2000 diagnostic.' }
if($CockpitS2000 -ne 'Off' -and !$nativeMenus -and $Car -cne 's20') { throw 'The cockpit prototype is for the Honda S2000 only.' }
if($PreviewVrFixes -and ($Mode -ne 'VR' -or $DiagnosticProxy -or $HeadsetVisibilityCandidate -or $FlickerDiagnostic)) { throw 'Preview VR fixes require VR and cannot be combined with diagnostic overrides.' }
if($HeadsetVisibilityCandidate -and ($Mode -ne 'VR' -or !$DiagnosticProxy)) { throw 'Headset visibility candidate requires VR and an explicit isolated proxy.' }
if($HeadsetVisibilityCandidate) { $FlickerDiagnostic=$true }
if($XrLayerBypassBase64 -and $Mode -ne 'VR') { throw 'OpenXR layer bypasses require a VR launch.' }
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Paths.ps1')
. (Join-Path $PSScriptRoot 'Recenter-Key.ps1')
Assert-RecenterKey $RecenterKey $RecenterModifiers
. (Join-Path $PSScriptRoot 'Recenter-Device.ps1')
Assert-RecenterDevice (Split-Path $PSScriptRoot -Parent) $RecenterDeviceBase64
. (Join-Path $PSScriptRoot 'User-Session.ps1')
. (Join-Path $PSScriptRoot 'Profiles.ps1')
$mutex=[Threading.Mutex]::new($false,'Global\GRID2VR.Session')
$locked=$false
$receipt=$null
$sessionLaps=if($Track.StartsWith('p2p/',[StringComparison]::Ordinal)){1}else{$Laps}
try {
    try {$locked=$mutex.WaitOne(0)} catch [Threading.AbandonedMutexException] {$locked=$true}
    if(!$locked) { throw 'A GRID2VR session worker is already running.' }
    if(Get-UserSession $root) { throw 'Recover the pending user session first.' }
    $runLogs=New-Grid2LogDirectory $root
    $worker=Get-Process -Id $PID
    $log=Join-Path $runLogs 'user-session.log'
    $receipt=@{schema=1;workerId=$PID;workerStartedUtc=$worker.StartTime.ToUniversalTime().ToString('o');
        mode=$Mode;launchMode=$LaunchMode;runtime=$XrRuntime;car=$Car;track=$Track;laps=$sessionLaps;lighting=$(if($LaunchMode -in @('Practice','Race')){$Lighting}else{$null});opponents=$(if($LaunchMode -eq 'Race'){$Opponents}else{0});headsetScale=$HeadsetScale;previewVrFixes=[bool]$PreviewVrFixes;skipIntro=[bool]$SkipIntro;diagnosticLogging=[bool]$DiagnosticLogging;recenterKey=$RecenterKey;recenterModifiers=$RecenterModifiers;state='starting';message="Preparing $LaunchMode session";log=$log;logDirectory=$runLogs}
    if($nativeMenus) { $receipt.car=$null; $receipt.track=$null; $receipt.laps=$null }
    $receipt.opponentCars=if($LaunchMode -eq 'Race'){$OpponentCars.ToLowerInvariant()}else{$null}
    $receipt.desktopBorderlessRequested=($Mode -eq 'Desktop' -and [bool]$DesktopBorderless)
    $receipt.chaseCameraObserver=[bool]$ChaseCameraObserver
    $receipt.chaseCameraRequested=$chase.requested
    $receipt.vrMirrorBorderlessRequested=($Mode -eq 'VR' -and [bool]$VrMirrorBorderless)
    $receipt.vrHud=@{enabled=($Mode -eq 'VR');distance=$HudDistance;followView=[bool]$HudFollowView;hiddenElements=$HudHiddenElements;placement=$HudPlacement}
    $receipt.wheelRotationRequested=$WheelRotation
    Write-UserSessionStatus $root $receipt
    $headsetResolution=$null
    $sceneArguments=@()
    $layerBypasses=@()
    if($XrLayerBypassBase64) {
        . (Join-Path $PSScriptRoot 'OpenXR-Layers.ps1')
        # Approved in the launcher. A layer registration changed since then is not bypassed.
        $layerBypasses=@(Select-Grid2VrLayerBypasses (ConvertFrom-Grid2VrLayerTransport $XrLayerBypassBase64) (Get-Grid2VrApiLayers))
        $receipt.xrLayerBypasses=@($layerBypasses | ForEach-Object { $_.layerName })
    }
    if($VrRenderScale) {
        if($Mode -ne 'VR') { throw 'Headset-relative resolution requires a VR launch.' }
        . (Join-Path $PSScriptRoot 'Headset-Resolution.ps1')
        $receipt.message='Reading connected headset resolution...'
        Write-UserSessionStatus $root $receipt
        $headset=Get-ConnectedHeadsetResolution $root $XrRuntime $layerBypasses (Join-Path $runLogs 'headset-query.txt') -ReportSuccess:$DiagnosticLogging
        $headsetResolution=Get-HeadsetResolutionPlan $headset.width $headset.height $VrRenderScale $VrFieldOfView $VrFieldOfViewCrop
        $receipt.headsetResolution=$headsetResolution
        $receipt.headset=$headset
        $sceneArguments=@('--scene-width',$headsetResolution.sceneWidth,'--scene-height',$headsetResolution.sceneHeight)
    }
    $career=Get-LaunchProfile $root
    $receipt.career=$career
    $receipt.cockpitS2000=$CockpitS2000
    $receipt.cockpitModeRequested=$CockpitMode
    $receipt.desktopSeatPositionRequested=[bool]$DesktopSeatPosition
    $receipt.desktopCockpitFov=$DesktopCockpitFov
    $receipt.cockpitMode=$CockpitMode
    $receipt.cockpitTextures=$CockpitTextures
    $receipt.cockpitExposureLimit=($Mode -eq 'VR' -and $CockpitMode -ne 'Off' -and !$NativeCockpitExposure)
    $receipt.hideImpactGlitch=($Mode -eq 'VR' -and !$NativeImpactEffect)
    $receipt.hideLensDust=($Mode -eq 'VR' -and [bool]$HideLensDust)
    $receipt.rearMirrors=($Mode -eq 'VR' -and [bool]$RearMirrors -and [bool]$NativeLeftEye)
    $receipt.forceFeedback=if($ForceFeedback){$ForceFeedback}else{$null}
    $rumbleValues=@()
    if($Rumble) {
        $rumbleValues=@($Rumble.Split(',') | ForEach-Object { [int]$_ })
        if($rumbleValues[0] -lt 100 -or $rumbleValues[0] -gt 400 -or $rumbleValues[1] -gt 100 -or $rumbleValues[2] -gt 100) { throw 'Controller rumble settings are out of range.' }
    }
    $receipt.vrReplayCameras=[bool]$VrReplayCameras
    $receipt.vrGarageMenus=[bool]$VrGarageMenus
    $receipt.nativeLeftEye=($Mode -eq 'VR' -and [bool]$NativeLeftEye)
    $receipt.sponsorDepthBias=($Mode -eq 'VR' -and [bool]$SponsorDepthBias)
    $receipt.cockpitDepthPrecision=($Mode -eq 'VR' -and [bool]$CockpitDepthPrecision)
    $receipt.performanceDisplay=($Mode -eq 'VR' -and [bool]$PerformanceDisplay)
    $receipt.performanceFollowView=[bool]$PerformanceFollowView
    $receipt.removeCinemaMatte=($Mode -eq 'VR')
    Write-UserSessionStatus $root $receipt
    if($PreviewVrFixes) {
        $receipt.message='Checking the VR renderer...'
        Write-UserSessionStatus $root $receipt
        . (Join-Path $PSScriptRoot 'Launcher-VrPreview.ps1')
        # Texture comparisons must use the same verified renderer in every mode.
        $DiagnosticProxy=Get-LauncherVrPreviewProxy -Root $root -HeadsetResolution:([bool]$headsetResolution)
        $HeadsetVisibilityCandidate=$true; $FlickerDiagnostic=$true
        $receipt.proxySha256=(Get-FileHash -LiteralPath $DiagnosticProxy).Hash.ToLowerInvariant()
        Write-UserSessionStatus $root $receipt
    }
    if($career.id -ne 'current') {
        $receipt.message='Preparing the selected career profile...'
        Write-UserSessionStatus $root $receipt
        $baseProxy=if($DiagnosticProxy){$DiagnosticProxy}else{Get-Grid2Proxy $root}
        $profileProxy=Get-CareerProfileProxy -Root $root -BaseProxy $baseProxy
        $receipt.proxySha256=(Get-FileHash -LiteralPath $profileProxy).Hash.ToLowerInvariant()
        Write-UserSessionStatus $root $receipt
    }
    $python=Get-SessionPython $root
    $selection=Join-Path $runLogs 'selection'
    $receipt.message=if($nativeMenus){'Preparing the game menus...'}else{'Preparing the selected car, track and race options...'}
    Write-UserSessionStatus $root $receipt
    if($nativeMenus) {
        # Normal and Online use native menus and no selected flow.
        New-Item -ItemType Directory -Path $selection -ErrorAction Stop | Out-Null
    } else {
        $bank=if($LaunchMode -eq 'Practice'){'practice-menus-20261106'}else{'practice-flow-20261014'}
        $bundle=Join-Path (Get-Grid2DataRoot $root) $bank
        $selectionArguments=@('--game-root',(Get-Grid2GameRoot $root),'prepare','--output',$selection,'--car',$Car,'--track',$Track,'--laps',$sessionLaps,
            '--mode',$LaunchMode.ToLowerInvariant(),'--control','human','--practice-bundle',$bundle,'--lighting',$Lighting)
        if($LaunchMode -eq 'Race') { $selectionArguments+=@('--opponents',$Opponents,'--opponent-cars',$OpponentCars.ToLowerInvariant()) }
        $prepared=& $python (Join-Path $PSScriptRoot 'session_config.py') @selectionArguments
        if($LASTEXITCODE) { throw "$LaunchMode selection could not be prepared." }
        $prepared | Write-Output
        $content=($prepared | ConvertFrom-Json).carContent
        if($content.dlc -and !$content.cockpitAvailable) {
            $CockpitMode='Off'
            $receipt.cameraNote='DLC car uses original game cameras; custom cockpit unavailable.'
        }
    }
    $receipt.cockpitMode=$CockpitMode
    $receipt.cockpitExposureLimit=($Mode -eq 'VR' -and $CockpitMode -ne 'Off' -and !$NativeCockpitExposure)
    $hardware=Join-Path $selection 'hardware-settings.xml'
    $receipt.message='Preparing graphics settings...'
    Write-UserSessionStatus $root $receipt
    $qualityArguments=@()
    if($GraphicsQualityBase64) { $qualityArguments=@('--quality-base64',$GraphicsQualityBase64) }
    # Engine and braking rumble read GRID 2's motion telemetry: the player's own <motion>, as it is
    # now, decides whether the session sends it to its own port or keeps the player's. A D-BOX rig
    # (ip="dbox" with D-BOX's software installed) keeps the player's <motion>, without engine or braking.
    if($rumbleValues.Count -and ($rumbleValues[1] -or $rumbleValues[2])) {
        $playerSettings=Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\GRID 2\hardwaresettings\hardware_settings_config.xml'
        Assert-HardwareSettingsPath $playerSettings | Out-Null
        $qualityArguments+=@('--rumble-telemetry-from',$playerSettings)
    }
    $graphics=& $python (Join-Path $PSScriptRoot 'graphics_profile.py') --output $hardware --game-root (Get-Grid2GameRoot $root) --mode $Mode --render-scale $RenderScale --desktop-vsync $DesktopVSync --desktop-msaa $DesktopMsaa --vr-msaa $VrMsaa --tree-detail $TreeDetail --object-detail $ObjectDetail --crowd-detail $CrowdDetail --texture-filtering $TextureFiltering @sceneArguments @qualityArguments
    if($LASTEXITCODE) { throw 'Graphics profile could not be prepared; nothing deployed.' }
    $receipt.graphics=$graphics | ConvertFrom-Json
    $graphics | Set-Content -LiteralPath (Join-Path $selection 'graphics-profile.json') -Encoding utf8
    $rumbleRequest=''
    if($rumbleValues.Count) {
        $telemetry=$receipt.graphics.rumbleTelemetry
        $receipt.rumble=[ordered]@{strength=$rumbleValues[0];engine=$rumbleValues[1];braking=$rumbleValues[2];telemetry=$null;port=$null;note=$null}
        if($telemetry -and $telemetry.mode -in @('session','own')) {
            $rumbleRequest=($rumbleValues -join ',')+",$($telemetry.port),$($telemetry.mode)"
            $receipt.rumble.telemetry=$telemetry.mode; $receipt.rumble.port=$telemetry.port
        } else {
            $rumbleRequest="$($rumbleValues[0]),0,0"
            if($telemetry) {
                $receipt.rumble.telemetry=if($telemetry.mode -eq 'dbox'){'dbox'}else{'none'}
                $receipt.rumble.note="No engine or braking rumble: $($telemetry.reason)."
                [IO.File]::AppendAllText($log,"Controller rumble: $($receipt.rumble.note)"+[Environment]::NewLine)
            }
        }
    }
    $parameters=@{Mode=$(if($Preflight){'Preflight'}elseif($Mode -eq 'VR'){'Headset'}else{'Desktop'});XrRuntime=$XrRuntime;
        RunLogDirectory=$runLogs;RuntimeSession=$true;UntilExit=$true;BackgroundPlay='Suppress';RecenterKey=$RecenterKey;RecenterModifiers=$RecenterModifiers;
        # Request early; the native owner waits for its live renderer, camera,
        # visibility and tracking guards rather than a fixed race-start delay.
        HardwareSettingsFile=$hardware;HeadsetScale=$HeadsetScale;CaptureAfterSeconds=1;TimeoutSeconds=150;PythonPath=$python;
        FlickerDiagnostic=[bool]$FlickerDiagnostic;DiagnosticProxy=$DiagnosticProxy;ChaseCameraObserver=[bool]$ChaseCameraObserver;
        ForceSceneResolution=($Mode -eq 'VR');VrMirrorBorderless=[bool]$VrMirrorBorderless;DesktopBorderless=$DesktopBorderless;SkipIntro=[bool]$SkipIntro;DiagnosticLogging=[bool]$DiagnosticLogging;DrivingControls=$DrivingControls}
    if($nativeMenus) { $parameters.NormalLaunch=$true; $parameters.OnlineLaunch=($LaunchMode -eq 'Online') } else { $parameters.SessionDirectory=$selection }
    $parameters.DeviceClaim=$DeviceClaim
    if($layerBypasses.Count) { $parameters.XrLayerBypass=@($layerBypasses | ForEach-Object { $_.disableVariable }) }
    if($headsetResolution) {
        $parameters.HeadsetWidth=$headsetResolution.width; $parameters.HeadsetHeight=$headsetResolution.height; $parameters.VrRenderScale=$VrRenderScale; $parameters.VrFieldOfView=$VrFieldOfView; $parameters.VrFieldOfViewCrop=$VrFieldOfViewCrop
    }
    $parameters.ChaseFreeLook=$ChaseFreeLook; $parameters.ChaseKeepAngle=$ChaseKeepAngle; $parameters.ChaseMouseMode=$ChaseMouseMode
    $parameters.ChaseMaxZoomOut=$ChaseMaxZoomOut; $parameters.ChaseMouseSensitivity=$ChaseMouseSensitivity
    $parameters.ChaseStickSensitivity=$ChaseStickSensitivity; $parameters.ChaseInvertVertical=$ChaseInvertVertical; $parameters.ChaseHorizontalOnly=$ChaseHorizontalOnly
    $parameters.HudDistance=$HudDistance; $parameters.HudFollowView=$HudFollowView; $parameters.HudHiddenElements=$HudHiddenElements
    $parameters.HudPlacement=$HudPlacement
    $parameters.WheelRotation=$WheelRotation
    $parameters.VrReplayCameras=$VrReplayCameras
    $parameters.VrGarageMenus=$VrGarageMenus
    $parameters.NativeLeftEye=$(if($Mode -eq 'VR' -and $NativeLeftEye){'Replace'}else{'Off'})
    $parameters.SponsorDepthBias=($Mode -eq 'VR' -and [bool]$SponsorDepthBias)
    $parameters.CockpitDepthPrecision=($Mode -eq 'VR' -and [bool]$CockpitDepthPrecision)
    $parameters.PerformanceDisplay=($Mode -eq 'VR' -and [bool]$PerformanceDisplay)
    $parameters.PerformanceFollowView=$PerformanceFollowView
    $parameters.RemoveCinemaMatte=($Mode -eq 'VR')
    if($HeadsetVisibilityCandidate) {
        $parameters.HeadsetVisibilityCandidate=$true
        $parameters.TrackedVisibility=$true; $parameters.MirrorPreview=$true
        $parameters.VisibilityCapture=$true; $parameters.InstanceCapacity='Expand'
    }
    if($Mode -eq 'Desktop') { $parameters.PlayerControlOnly=$true }
    $parameters.CockpitS2000=$CockpitS2000
    $parameters.CockpitMode=$CockpitMode
    $parameters.DesktopSeatPosition=$DesktopSeatPosition
    $parameters.DesktopCockpitFov=$DesktopCockpitFov
    $parameters.NativeCockpitExposure=[bool]$NativeCockpitExposure
    $parameters.NativeImpactEffect=[bool]$NativeImpactEffect
    $parameters.HideLensDust=[bool]$HideLensDust
    $parameters.RearMirrors=[bool]$RearMirrors
    $parameters.ForceFeedback=$ForceFeedback
    $parameters.Rumble=$rumbleRequest
    $parameters.CockpitTextures=$CockpitTextures
    if($Mode -eq 'VR') { $parameters.RecenterDeviceBase64=$RecenterDeviceBase64; $parameters.RecenterTilt=[bool]$RecenterTilt }
    $parameters.CareerProfile=$career.id
    # The worker owns its log; closing the launcher cannot close a redirected pipe
    # under a running session. Bound the log even for a user-run session.
    $receipt.message='Checking game files and launch requirements...'
    Write-UserSessionStatus $root $receipt
    & (Join-Path $PSScriptRoot 'Run-StereoProbe.ps1') @parameters | ForEach-Object {
        if($_ -is [string] -and $_.StartsWith('GRID2VR_LAUNCH|',[StringComparison]::Ordinal)) {
            $receipt.message=$_.Substring('GRID2VR_LAUNCH|'.Length)
            Write-UserSessionStatus $root $receipt
        }
        if($_ -ceq 'GRID2VR_GAME_WINDOW_READY') {
            $receipt.gameWindowReady=$true
            $receipt.message=if($Mode -eq 'VR'){'Game window open; waiting for the scene and headset...'}else{'GRID 2 window is open.'}
            Write-UserSessionStatus $root $receipt
        }
        if($_ -is [string] -and $_ -like 'Diagnostic evidence: *') {
            $receipt.run=Get-SessionRun $root $_.Substring('Diagnostic evidence: '.Length)
        }
        if(!(Test-Path -LiteralPath $log) -or (Get-Item -LiteralPath $log).Length -lt 128KB) {
            $line=[string]$_
            if($line.Length -gt 8192) { $line=$line.Substring(0,8192) }
            [IO.File]::AppendAllText($log,$line+[Environment]::NewLine)
        }
        $_
    }
    $receipt.state='complete'; $receipt.message=if($Preflight){if($headsetResolution){'Preflight passed; headset queried without starting a game or VR session.'}else{'Preflight passed; no game or runtime opened.'}}else{'Session ended; original files restored.'}
} catch {
    if($receipt) {
        $receipt.state='failed'; $receipt.message=$_.Exception.Message
        $failure=($_.Exception.ToString()+[Environment]::NewLine+$_.ScriptStackTrace)
        if($failure.Length -gt 16384) { $failure=$failure.Substring(0,16384) }
        if(!(Test-Path -LiteralPath $log) -or (Get-Item -LiteralPath $log).Length -lt 128KB) {
            [IO.File]::AppendAllText($log,$failure+[Environment]::NewLine)
        }
    }
    throw
} finally {
    try {
        if($receipt) {
            if($receipt.run) {
                $sizeReceipt=Join-Path $receipt.run 'scene-resolution.json'
                if(Test-Path -LiteralPath $sizeReceipt) { try { $receipt.resolution=Read-SessionJson $sizeReceipt } catch {} }
                $performanceReceipt=Join-Path $receipt.run 'performance-summary.json'
                if(Test-Path -LiteralPath $performanceReceipt) { try { $receipt.performance=Read-SessionJson $performanceReceipt } catch {} }
                $runtimeReceipt=Join-Path $receipt.run 'runtime-summary.json'
                if(Test-Path -LiteralPath $runtimeReceipt) {
                    try {
                        $runtime=Read-SessionJson $runtimeReceipt
                        $receipt.backgroundPlayVerification=$runtime.backgroundPlayVerification
                        if($receipt.state -eq 'complete' -and $runtime.backgroundPlayVerification -eq 'not_observed') {
                            $receipt.message+=' Background play was not verified (no activation receipt).'
                        }
                    } catch {}
                }
            }
            Write-UserSessionStatus $root $receipt
        }
    }
    finally {
        if($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}
