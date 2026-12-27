param(
    [ValidateSet('Run','Restore')][string]$Action = 'Run',
    [string]$GameRoot = '',
    [string]$JournalPath = '',
    [string]$RunLogDirectory = '',
    [ValidateSet('Active','Inactive')][string]$ProxyMode = 'Active',
    [ValidateSet('Probe','Benchmark')][string]$RunKind = 'Probe',
    [switch]$EngineTrace,
    [switch]$CaptureStageTargets,
    [switch]$TraceSceneBoundary,
    [switch]$TraceVisibility,
    [switch]$ExpandVisibility,
    [switch]$ReplayOnce,
    [switch]$TraceReplayWork,
    [switch]$TraceReplaySamples,
    [switch]$VerifyFreshReplayColor,
    [switch]$WaitForClipTransition,
    [switch]$ReplayEyeOffset,
    [ValidateRange(1,900)][int]$ReplayEyeFrames=1,
    [ValidateSet(-90,-60,-15,0,15,60,90)][int]$ReplayEyeYawDegrees=0,
    [switch]$ReplayAsymmetricFov,
    [switch]$ReplayFullPose,
    [switch]$ReplayStereo,
    [switch]$CompactStereoTrace,
    [string]$RecordedViewsFile='',
    [switch]$XrSessionProbe,
    [switch]$XrProjection,
    [ValidateSet(25,50,75,100,125,150,175,200)][int]$HeadsetScale=100,
    [int]$HeadsetWidth=0,[int]$HeadsetHeight=0,[int]$VrRenderScale=0,
    [ValidateRange(10,100)][int]$VrFieldOfView=100,
    [ValidateSet('All','Vertical')][string]$VrFieldOfViewCrop='All',
    [switch]$DisableMotionBlur,
    [switch]$ScreenUiStereo,
    [ValidateSet('Off','Compare','Replace')][string]$NativeLeftEye='Off',
    [switch]$SponsorDepthBias,
    [switch]$CockpitDepthPrecision,
    [switch]$FrontendSceneAudit,
    [switch]$WaitForStereoStart,
    [switch]$RuntimeSession,
    [switch]$SkipIntro,
    [switch]$RemoveCinemaMatte,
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
    # Controller rumble: STRENGTH,ENGINE,BRAKE[,PORT,session|own] (Start-UserSession decides the telemetry).
    [ValidatePattern('^$|^\d{3},\d{1,3},\d{1,3}(,\d{1,5},(session|own))?$')][string]$Rumble='',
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
    [string]$CareerProfile='current',
    [ValidateRange(1.0,20.0)][ValidateScript({ $_ * 2 -eq [decimal]::Truncate($_ * 2) })][decimal]$HudDistance=1,
    [ValidateSet(0,1)][int]$HudFollowView=0,
    # Size (%), height and sideways (degrees) of the VR HUD; empty is 100,0,0.
    [ValidatePattern('^$|^\d{2,3},-?\d{1,2},-?\d{1,2}$')][string]$HudPlacement='',
    # The player's wheel rotation in degrees, lock to lock, for the cockpit wheel; 0 leaves the game's 90 degrees each way.
    [ValidateScript({ $_ -eq 0 -or ($_ -ge 180 -and $_ -le 2520) })][int]$WheelRotation=0,
    [ValidateSet(0,1)][int]$VrReplayCameras=1,
    [ValidateSet(0,1)][int]$VrGarageMenus=1,
    [ValidateRange(0,31)][int]$HudHiddenElements=1,
    [switch]$PerformanceDisplay,
    [ValidateSet(0,1)][int]$PerformanceFollowView=1,
    [switch]$MsaaAudit,
    [switch]$ExposureAudit,
    [int]$SceneWidth=0,
    [int]$SceneHeight=0,
    [switch]$VrMirrorBorderless,
    [ValidateSet(0,1)][int]$DesktopBorderless=1,
    [switch]$FlickerDiagnostic,
    [switch]$AutoCaptureFlicker,
    [switch]$FlickerSignTarget,
    [switch]$NativeVisibilityControl,
    [switch]$TrackedVisibility,
    [switch]$HeadsetVisibilityCandidate,
    [switch]$MirrorPreview,
    [switch]$VisibilityCapture,
    [ValidateSet('Off','Observe','Expand')][string]$InstanceCapacity='Off',
    [ValidateRange(1,600)][int]$FlickerCaptureAfterPairs=120,
    [ValidateRange(0,180)][int]$FlickerObservationSeconds=0,
    [string]$DiagnosticProxy='',
    [int]$RecenterKey=121,
    [int]$RecenterModifiers=0,
    [switch]$RecenterTilt,
    [string]$RecenterDeviceBase64="",
    [switch]$UntilExit,
    [ValidateSet('Off','Observe','Human')][string]$PlayerControlProbe='Off',
    [switch]$PlayerControlOnly,
    [ValidateSet('Off','Observe','Suppress')][string]$BackgroundPlay='Off',
    [switch]$ProfileReplay,
    [Alias('SteamVrRuntime')][string]$XrRuntimeManifest='C:\Program Files\Virtual Desktop Streamer\OpenXR\virtualdesktop-openxr-32.json',
    [switch]$DefaultOpenXrRuntime,
    [switch]$RepeatAoDraw,
    [switch]$RepeatShadowDraw,
    [switch]$NormalizeShadowBindings,
    [switch]$IsolateReplayModels,
    [switch]$RestoreReplayComputeState,
    [switch]$SortReplayVpl,
    [switch]$IsolateReplayShadowSampler,
    [switch]$KeepCaptures,
    [switch]$DeferCaptureFinalization,
    [string]$PythonPath='',
    [string]$SessionDirectory='',
    [switch]$NormalLaunch,
    [switch]$OnlineLaunch,
    # Unattended fake-VR flicker runs only: a deterministic look-around sweep for SteamVR's
    # motionless virtual headset. The renderer refuses it for a runtime that names an adapter.
    [switch]$HeadMotion,
    [string[]]$XrLayerBypass=@(),
    [ValidateRange(1,300)][int]$CaptureAfterSeconds = 30,
    [ValidateRange(30,600)][int]$TimeoutSeconds = 90,
    # How long a launch may take before any game process appears. Fake-VR runs wait
    # longer: Steam holds the launch on VR prompts no one answers in a virtual headset.
    [ValidateRange(60,600)][int]$GameStartSeconds = 60
)
$ErrorActionPreference='Stop'
if($ChaseCameraObserver -and $ChaseFreeLook) { throw 'Chase-camera controls and the passive observer cannot run together.' }
if($ChaseFreeLook -and (!$RuntimeSession -or $ProxyMode -ne 'Active')) { throw 'Chase-camera controls require an active user runtime session.' }
. (Join-Path $PSScriptRoot 'Chase-Camera.ps1')
$chase=Get-Grid2ChaseConfiguration -ChaseFreeLook $ChaseFreeLook -ChaseKeepAngle $ChaseKeepAngle -ChaseMouseMode $ChaseMouseMode -ChaseMaxZoomOut $ChaseMaxZoomOut -ChaseMouseSensitivity $ChaseMouseSensitivity -ChaseStickSensitivity $ChaseStickSensitivity -ChaseInvertVertical $ChaseInvertVertical -ChaseHorizontalOnly $ChaseHorizontalOnly
if($Action -eq 'Run' -and $NormalLaunch -and ($SessionDirectory -or !$RuntimeSession -or $PlayerControlProbe -ne 'Off' -or $RunKind -ne 'Probe')) { throw 'Normal launch requires the guarded runtime without a selected session or input probe.' }
if($OnlineLaunch -and !$NormalLaunch) { throw 'Online launch uses the native menus of a Normal launch.' }
if($HeadMotion -and (!$XrSessionProbe -or !$XrProjection -or !$RuntimeSession -or !$AutoCaptureFlicker -or $UntilExit -or $NormalLaunch -or $RecordedViewsFile)) { throw 'Head motion is for unattended fake-VR flicker runs only.' }
if($MsaaAudit -and (!$RuntimeSession -or !$FlickerDiagnostic -or !$DiagnosticProxy -or $UntilExit -or $XrSessionProbe)) { throw 'MSAA audit requires an isolated bounded desktop diagnostic.' }
if($Action -eq 'Run' -and $ExposureAudit -and (!$RuntimeSession -or !$FlickerDiagnostic -or !$AutoCaptureFlicker -or !$DiagnosticProxy -or $UntilExit -or $XrSessionProbe -or $XrProjection -or $NormalLaunch)) { throw 'Exposure audit requires an isolated bounded unattended desktop diagnostic.' }
if($Action -eq 'Run' -and ($SceneWidth -or $SceneHeight) -and (!$RuntimeSession -or $PlayerControlOnly -or $SceneWidth -lt 320 -or $SceneWidth -gt 8192 -or $SceneHeight -lt 180 -or $SceneHeight -gt 8192 -or [long]$SceneWidth*$SceneHeight -gt 64MB)) { throw 'Invalid native VR scene-size request.' }
$headsetResolution=$null
if($HeadsetWidth -or $HeadsetHeight -or $VrRenderScale) {
    . (Join-Path $PSScriptRoot 'Headset-Resolution.ps1')
    $headsetResolution=Get-HeadsetResolutionPlan $HeadsetWidth $HeadsetHeight $VrRenderScale $VrFieldOfView $VrFieldOfViewCrop
    if(!$XrProjection -or !$RuntimeSession -or $PlayerControlOnly -or $SceneWidth -ne $headsetResolution.sceneWidth -or $SceneHeight -ne $headsetResolution.sceneHeight) { throw 'Headset and scene resolution requests do not match.' }
}
if($Action -eq 'Run' -and $VrMirrorBorderless -and (!$RuntimeSession -or !$UntilExit -or !$XrProjection -or $PlayerControlOnly -or !$SceneWidth -or !$SceneHeight)) { throw 'Borderless VR mirror requires a user VR session with scene resolution enforcement.' }
if($Action -eq 'Run' -and $ScreenUiStereo -and (!$RuntimeSession -or !$ReplayStereo -or !$ReplayFullPose -or !$ReplayAsymmetricFov -or !$TraceReplayWork)) { throw 'UI stereo candidate requires a fully posed stereo runtime and replay instrumentation.' }
if($Action -eq 'Run' -and $FlickerObservationSeconds -and (!$TrackedVisibility -or !$VisibilityCapture -or !$AutoCaptureFlicker -or !$RuntimeSession -or !$RecordedViewsFile -or $XrSessionProbe -or $XrProjection -or $UntilExit -or $HeadsetVisibilityCandidate -or $CaptureAfterSeconds+$FlickerObservationSeconds+20 -ge $TimeoutSeconds)) { throw 'Extended observation requires bounded simulated tracked visibility with reduced capture and enough timeout.' }
if($Action -eq 'Run' -and $HeadsetVisibilityCandidate -and (!$RuntimeSession -or !$UntilExit -or !$FlickerDiagnostic -or !$TrackedVisibility -or !$MirrorPreview -or !$VisibilityCapture -or $InstanceCapacity -ne 'Expand' -or !$DiagnosticProxy -or !$XrSessionProbe -or !$XrProjection -or !$ReplayStereo -or !$ReplayFullPose -or !$ReplayAsymmetricFov -or !$ExpandVisibility -or $AutoCaptureFlicker -or $RecordedViewsFile -or $NativeVisibilityControl -or $FlickerSignTarget -or $PlayerControlOnly -or $PlayerControlProbe -ne 'Off' -or $WaitForStereoStart -or $RunKind -ne 'Probe')) { throw 'Headset visibility candidate requires isolated live-XR human practice with qualified capacity and no recorded/automatic capture.' }
if($Action -eq 'Run' -and $InstanceCapacity -ne 'Off' -and (!$TrackedVisibility -or !$VisibilityCapture)) { throw 'Instance-capacity diagnostics require tracked visibility and reduced capture.' }
if($Action -eq 'Run' -and $VisibilityCapture -and ((!$TrackedVisibility -and !$NativeVisibilityControl) -or $FlickerSignTarget)) { throw 'Visibility-only capture requires a tracked or native visibility diagnostic without sign-target capture.' }
if($Action -eq 'Run' -and $MirrorPreview -and !$TrackedVisibility) { throw 'Mirror preview requires the isolated tracked-visibility diagnostic.' }
if($Action -eq 'Run' -and $TrackedVisibility -and !$HeadsetVisibilityCandidate -and ($NativeVisibilityControl -or !$RuntimeSession -or !$FlickerDiagnostic -or !$AutoCaptureFlicker -or !$ReplayStereo -or !$RecordedViewsFile -or !$ReplayFullPose -or !$ReplayAsymmetricFov -or !$ExpandVisibility -or $XrSessionProbe -or $XrProjection -or $UntilExit -or $WaitForStereoStart -or $PlayerControlOnly -or $PlayerControlProbe -ne 'Off' -or $RunKind -ne 'Probe')) { throw 'Tracked visibility requires exclusive bounded unattended simulated AI diagnostics.' }
if($Action -eq 'Run' -and $NativeVisibilityControl -and (!$RuntimeSession -or !$FlickerDiagnostic -or !$AutoCaptureFlicker -or !$ReplayStereo -or !$RecordedViewsFile -or $XrSessionProbe -or $XrProjection -or $UntilExit -or $WaitForStereoStart -or $PlayerControlOnly -or $PlayerControlProbe -ne 'Off' -or $RunKind -ne 'Probe')) { throw 'Native-visibility control requires bounded unattended simulated AI diagnostics.' }
if($Action -eq 'Run' -and $FlickerSignTarget) {
    if(!$RuntimeSession -or !$FlickerDiagnostic -or !$AutoCaptureFlicker -or !$ReplayStereo -or !$RecordedViewsFile -or $XrSessionProbe -or $XrProjection -or $UntilExit -or $WaitForStereoStart -or $PlayerControlOnly -or $PlayerControlProbe -ne 'Off' -or $RunKind -ne 'Probe') { throw 'Sign-target capture requires unattended simulated AI flicker diagnostics.' }
    if($PSBoundParameters.ContainsKey('FlickerCaptureAfterPairs') -and $FlickerCaptureAfterPairs -ne 1) { throw 'Sign-target capture must be requested after the first stereo pair.' }
    $FlickerCaptureAfterPairs=1
}
if($Action -eq 'Run' -and $RemoveCinemaMatte -and (!$RuntimeSession -or !$ReplayStereo -or $PlayerControlOnly -or
    (!$XrProjection -and (!$RecordedViewsFile -or !$FlickerDiagnostic -or !$AutoCaptureFlicker -or !$DiagnosticProxy -or $UntilExit)))) {
    throw 'Cinema matte removal requires VR or an explicit bounded simulated-eye diagnostic.'
}
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Paths.ps1')
. (Join-Path $PSScriptRoot 'Recenter-Key.ps1')
Assert-RecenterKey $RecenterKey $RecenterModifiers
. (Join-Path $PSScriptRoot 'Recenter-Device.ps1')
. (Join-Path $PSScriptRoot 'Borderless-Desktop.ps1')
Assert-RecenterDevice (Split-Path $PSScriptRoot -Parent) $RecenterDeviceBase64
. (Join-Path $PSScriptRoot 'Practice-Flow.ps1')
. (Join-Path $PSScriptRoot 'Device-Preset.ps1')
. (Join-Path $PSScriptRoot 'Native-Startup.ps1')
. (Join-Path $PSScriptRoot 'Cinema-Matte.ps1')
. (Join-Path $PSScriptRoot 'Cockpit-Camera.ps1')
. (Join-Path $PSScriptRoot 'Cockpit-Assets.ps1')
. (Join-Path $PSScriptRoot 'Instance-Capacity.ps1')
. (Join-Path $PSScriptRoot 'OpenXR-Runtime.ps1')
. (Join-Path $PSScriptRoot 'Flicker-Automation.ps1')
if(!$GameRoot) { $GameRoot=Get-Grid2GameRoot $root }
$game=[IO.Path]::GetFullPath($GameRoot).TrimEnd('\')
$journalPath=if($JournalPath){[IO.Path]::GetFullPath($JournalPath)}else{Join-Path (Get-Grid2DataRoot $root) 'diagnostic-pending.json'}
$allowed=@('d3d11.dll','GRID2VR.diagnostic-session','GRID2VR.session.xml')
function Restore-Diagnostic {
    if (!(Test-Path -LiteralPath $journalPath)) { return }
    if (Get-Process grid2,grid2_avx -ErrorAction SilentlyContinue) { throw 'The game must exit before removing the diagnostic proxy.' }
    $journal=Get-Content -LiteralPath $journalPath -Raw | ConvertFrom-Json
    if ($journal.gameRoot -ne $game) { throw 'Recovery journal belongs to a different installation.' }
    foreach ($entry in $journal.files) {
        if ($entry.name -notin $allowed) { throw 'Unexpected journal target.' }
        $target=[IO.Path]::GetFullPath((Join-Path $game $entry.name))
        if ([IO.Path]::GetDirectoryName($target) -ne $game) { throw 'Recovery target escapes the game root.' }
        if (Test-Path -LiteralPath $target) {
            if (((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Recovery target is linked.' }
            if ((Get-FileHash -LiteralPath $target).Hash -ne $entry.sha256) { throw "Changed diagnostic file retained: $target" }
        }
    }
    if($journal.cockpitCamera) { Restore-CockpitCamera $game $journal.run $journal.cockpitCamera }
    if($journal.cockpitAssets) { Restore-CockpitAssets $game $journal.run $journal.cockpitAssets }
    if($journal.cinemaMatte) { Restore-CinemaMatte $game $journal.run $journal.cinemaMatte }
    if($journal.instanceCapacity) { Restore-InstanceCapacity $game $journal.run $journal.instanceCapacity }
    if($journal.startupMovies) { Restore-StartupMovies $game $journal.run $journal.startupMovies }
    if($journal.practiceFlow) { Restore-PracticeFlow $game $journal.run $journal.practiceFlow }
    if($journal.devicePreset) { Restore-DevicePreset $game $journal.run $journal.devicePreset }
    foreach($entry in $journal.files) {
        $target=Join-Path $game $entry.name
        if(Test-Path -LiteralPath $target) {
            if((Get-FileHash -LiteralPath $target).Hash -ne $entry.sha256) { throw "Changed diagnostic file retained: $target" }
            Remove-Item -LiteralPath $target
        }
    }
    Move-Item -LiteralPath $journalPath -Destination (Join-Path $journal.run 'deployment-restored.json')
    Write-Output 'Diagnostic files removed; any owned practice flow restored and hash checked.'
}
if ($Action -eq 'Restore') { Restore-Diagnostic; return }
. (Join-Path $PSScriptRoot 'Game-Executable.ps1')
. (Join-Path $PSScriptRoot 'Launch-Backend.ps1')
$launchBackend=Get-Grid2LaunchBackend $game
Assert-Grid2LaunchCareer $launchBackend $CareerProfile
. (Join-Path $PSScriptRoot 'Driving-Controls.ps1')
$validatedDrivingControls=Read-DrivingControls $DrivingControls
$deviceClaimRequest=ConvertTo-DeviceClaimRequest $DeviceClaim
if (Test-Path -LiteralPath (Join-Path (Get-Grid2DataRoot $root) 'practice-flow-pending.json')) { throw 'Restore the earlier experimental practice flow before launching.' }
$selectedSession=$null
if ($SessionDirectory) {
    if (!$PythonPath) {
        $PythonPath=Get-Grid2Python $root
    }
    # Revalidate before creating a run, backup, journal or deployment file.
    $verified=& $PythonPath (Join-Path $PSScriptRoot 'session_config.py') --game-root $game verify --session $SessionDirectory
    if ($LASTEXITCODE) { throw 'Selected session validation failed; nothing deployed.' }
    $selectedSession=$verified | ConvertFrom-Json
}
if($CockpitS2000 -ne 'Off') {
    if(!$RuntimeSession -or !$UntilExit -or $PlayerControlProbe -ne 'Off' -or (!$NormalLaunch -and $selectedSession.selection.car -cne 's20')) { throw 'Cockpit prototype requires a user-run S2000 session or Normal mode.' }
    Assert-CockpitCameraOriginal $game
    $null=Get-CockpitCameraCandidate $root $CockpitS2000
}
$cockpitAssets=@()
$dlcCockpit=$null
$cockpitModeRequested=$CockpitMode
$desktopCockpit=$RuntimeSession -and $UntilExit -and $PlayerControlOnly -and !$XrProjection -and !$XrSessionProbe -and ($DesktopSeatPosition -or $DesktopCockpitFov)
if(($DesktopSeatPosition -or $DesktopCockpitFov) -and (!$desktopCockpit -or $CockpitMode -eq 'Off')) { throw 'Desktop seat/FOV requires a non-XR Desktop user session and cockpit camera.' }
if($selectedSession.carContent.dlc -and !$selectedSession.carContent.cockpitAvailable) { $CockpitMode='Off' }
if($CockpitMode -ne 'Off') {
    if(!$RuntimeSession -or (!$desktopCockpit -and !$ExposureAudit -and (!$UntilExit -or !$XrProjection)) -or ($PlayerControlOnly -and !$desktopCockpit) -or $PlayerControlProbe -ne 'Off' -or $CockpitS2000 -ne 'Off') { throw 'Cockpit assets require a VR user session, explicit Desktop seat/FOV or bounded exposure audit.' }
    if($NormalLaunch -or $selectedSession.carContent.dlc) {
        . (Join-Path $PSScriptRoot 'Dlc-Cockpit.ps1')
        $dlcCockpit=Get-DlcCockpitRequest $root $game $CockpitMode $selectedSession.selection.car ([bool]$NormalLaunch) -Desktop:([bool]$PlayerControlOnly) -ApplySeatPosition:(!$PlayerControlOnly -or [bool]$DesktopSeatPosition) -FovOffset:$DesktopCockpitFov -OfflineNormal:($NormalLaunch -and !$OnlineLaunch)
        if($dlcCockpit.cars.Count -and (!$UntilExit -or (!$XrProjection -and !$desktopCockpit))) { throw 'DLC cockpit cameras require a VR or explicit Desktop user session.' }
    }
    $startInCockpit=$UntilExit -and $XrProjection -and $selectedSession.control -eq 'human'
    $cockpitAssets=@(Get-CockpitAssetSelection $root $game $CockpitMode $selectedSession.selection.car ([bool]$NormalLaunch) $startInCockpit ([bool]$selectedSession.carContent.dlc) -ApplySeatPosition:(!$PlayerControlOnly -or [bool]$DesktopSeatPosition) -FovOffset:$DesktopCockpitFov -IncludeIntro:(!$PlayerControlOnly))
}
if ($PlayerControlProbe -ne 'Off' -and (!$RuntimeSession -or !$selectedSession -or $selectedSession.selection.mode -ne 'attract' -or (!$RecordedViewsFile -and !$PlayerControlOnly) -or $XrSessionProbe -or $XrProjection)) { throw 'Player input probes require a selected solo attract session and the desktop runtime.' }
if ($selectedSession -and $selectedSession.control -eq 'human' -and (!$RuntimeSession -or $PlayerControlProbe -ne 'Off')) { throw 'Human practice uses the guarded runtime and native controls, with the old input probe off.' }
if ($PlayerControlOnly -and (($PlayerControlProbe -eq 'Off' -and $BackgroundPlay -eq 'Off') -or $EngineTrace -or $CaptureStageTargets -or $ReplayOnce -or $RecordedViewsFile -or $ProxyMode -ne 'Active' -or $RunKind -ne 'Probe')) { throw 'Non-rendering probes require player control or background-play observations and cannot request engine rendering hooks or captures.' }
if ($BackgroundPlay -ne 'Off' -and (!$RuntimeSession -or $ProxyMode -ne 'Active')) { throw 'Background play requires an active guarded runtime session.' }
if($ChaseCameraObserver -and (!$RuntimeSession -or !$PlayerControlOnly -or !$UntilExit -or !$DiagnosticProxy -or $ProxyMode -ne 'Active')) { throw 'Chase observation requires an explicit non-rendering desktop proxy and a user-operated runtime session.' }
if ($UntilExit -and (!$RuntimeSession -or (!$NormalLaunch -and (!$selectedSession -or $selectedSession.control -ne 'human')) -or $RunKind -ne 'Probe')) { throw 'User-run sessions require guarded human practice/race or explicit Normal launch.' }
if ($RunKind -eq 'Benchmark' -and !$PSBoundParameters.ContainsKey('TimeoutSeconds')) { $TimeoutSeconds=240 }
if ($CaptureAfterSeconds -ge $TimeoutSeconds) { throw 'CaptureAfterSeconds must be less than TimeoutSeconds.' }
if ($RunKind -eq 'Probe' -and $ProxyMode -ne 'Active') { throw 'Short probes require an active proxy. Use -RunKind Benchmark for an inactive control.' }
if ($CaptureStageTargets -and !$EngineTrace) { throw 'CaptureStageTargets requires EngineTrace.' }
if ($TraceSceneBoundary -and !$EngineTrace) { throw 'TraceSceneBoundary requires EngineTrace.' }
if ($TraceVisibility -and !$EngineTrace) { throw 'TraceVisibility requires EngineTrace.' }
if ($ReplayOnce -and (!$TraceSceneBoundary -or !$EngineTrace -or !$CaptureStageTargets -or $RunKind -ne 'Probe' -or $ProxyMode -ne 'Active')) { throw 'ReplayOnce requires an active Probe with EngineTrace, TraceSceneBoundary and CaptureStageTargets.' }
if ($WaitForStereoStart -and (!$ReplayStereo -or !$ReplayOnce)) { throw 'WaitForStereoStart requires a guarded stereo probe.' }
if ($TraceReplayWork -and !$ReplayOnce) { throw 'TraceReplayWork requires ReplayOnce.' }
if ($TraceReplaySamples -and !$TraceReplayWork) { throw 'TraceReplaySamples requires TraceReplayWork.' }
if ($VerifyFreshReplayColor -and !$TraceReplayWork) { throw 'VerifyFreshReplayColor requires TraceReplayWork.' }
if ($WaitForClipTransition -and !$ReplayOnce) { throw 'WaitForClipTransition requires ReplayOnce.' }
if ($ReplayEyeOffset -and (!$TraceReplayWork -or ($WaitForClipTransition -and !$ReplayStereo))) { throw 'ReplayEyeOffset requires TraceReplayWork; targeted clip transitions require ReplayStereo.' }
if ($ReplayEyeFrames -gt 1 -and (!$ReplayEyeOffset -or !$RestoreReplayComputeState -or !$SortReplayVpl -or !$IsolateReplayShadowSampler -or !$NormalizeShadowBindings -or $IsolateReplayModels -or $RepeatAoDraw -or $RepeatShadowDraw -or $TraceReplaySamples)) { throw 'Eye sequences require ReplayEyeOffset, RestoreReplayComputeState, SortReplayVpl, IsolateReplayShadowSampler and NormalizeShadowBindings; model substitution and producer-repeat/MSAA experiments cannot be combined.' }
if ($ReplayEyeYawDegrees -ne 0 -and $ReplayEyeFrames -lt 2) { throw 'Rotated views require a bounded eye sequence with owned previous camera history.' }
if ([math]::Abs($ReplayEyeYawDegrees) -gt 15 -and !$ExpandVisibility) { throw 'Wide yaw probes require ExpandVisibility.' }
if ($ReplayAsymmetricFov -and $ReplayEyeFrames -lt 2) { throw 'Asymmetric FOV requires a bounded eye sequence with owned previous camera history.' }
if ($ReplayFullPose -and ($ReplayEyeFrames -lt 2 -or !$ExpandVisibility -or $ReplayEyeYawDegrees -ne 0)) { throw 'Full-pose probes require a bounded sequence, ExpandVisibility and no separate yaw request.' }
if ($ReplayStereo -and (!$ReplayFullPose -or !$ReplayAsymmetricFov)) { throw 'Stereo probes require ReplayFullPose and ReplayAsymmetricFov.' }
if ($CompactStereoTrace -and (!$ReplayStereo -or (!$VerifyFreshReplayColor -and !$RuntimeSession) -or $ReplayEyeFrames -lt 2)) { throw 'CompactStereoTrace requires a stereo sequence and VerifyFreshReplayColor for capture diagnostics.' }
if ($RuntimeSession -and !$PlayerControlOnly -and (!$ReplayStereo -or !$CompactStereoTrace -or !$DisableMotionBlur -or (!$RecordedViewsFile -and !$XrProjection) -or $WaitForStereoStart -or $KeepCaptures -or $ProfileReplay -or $WaitForClipTransition)) { throw 'RuntimeSession requires the full stereo path with recorded views or XR projection, motion blur disabled, and no capture/manual-gate experiments.' }
if ($ReplayEyeFrames -gt 120 -and !$CompactStereoTrace) { throw 'More than 120 frames requires CompactStereoTrace with bounded packed CPU evidence.' }
if ($RecordedViewsFile -and (!$CompactStereoTrace -or $XrSessionProbe -or $XrProjection -or !(Test-Path -LiteralPath $RecordedViewsFile -PathType Leaf))) { throw 'Recorded views require CompactStereoTrace, an existing input file and no OpenXR session.' }
if ($XrProjection -and (!$XrSessionProbe -or !$CompactStereoTrace -or !$DisableMotionBlur)) { throw 'XrProjection requires XrSessionProbe, CompactStereoTrace and DisableMotionBlur.' }
if ($DisableMotionBlur -and (!$ReplayStereo -or $ReplayEyeFrames -lt 2)) { throw 'DisableMotionBlur requires a bounded stereo sequence.' }
if ($ProfileReplay -and !$CompactStereoTrace) { throw 'ProfileReplay requires CompactStereoTrace.' }
if ($XrSessionProbe -and !$ReplayStereo) { throw 'OpenXR session probes require ReplayStereo.' }
if($DefaultOpenXrRuntime -and !$XrSessionProbe) { throw 'Default OpenXR requires an OpenXR session.' }
if ($XrSessionProbe) { $runtimeInfo=Resolve-Grid2VrRuntime $XrRuntimeManifest -DefaultRuntime:$DefaultOpenXrRuntime }
if ($XrLayerBypass.Count) {
    . (Join-Path $PSScriptRoot 'OpenXR-Layers.ps1')
    if (!$XrSessionProbe -or $XrLayerBypass.Count -gt 16 -or @($XrLayerBypass | Where-Object { !(Test-Grid2VrLayerDisableVariable $_) }).Count -or
        @($XrLayerBypass | Sort-Object -Unique).Count -ne $XrLayerBypass.Count) { throw 'Invalid OpenXR layer bypass request.' }
}
if ($ExpandVisibility -and (!$TraceVisibility -or $ReplayEyeFrames -lt 2)) { throw 'ExpandVisibility requires TraceVisibility and a bounded eye sequence.' }
if ($RepeatAoDraw -and !$TraceReplayWork) { throw 'RepeatAoDraw requires TraceReplayWork.' }
if ($RepeatShadowDraw -and !$TraceReplayWork) { throw 'RepeatShadowDraw requires TraceReplayWork.' }
if ($NormalizeShadowBindings -and !$TraceReplayWork) { throw 'NormalizeShadowBindings requires TraceReplayWork.' }
if ($IsolateReplayModels -and !$TraceReplayWork) { throw 'IsolateReplayModels requires TraceReplayWork.' }
if ($RestoreReplayComputeState -and !$TraceReplayWork) { throw 'RestoreReplayComputeState requires TraceReplayWork.' }
if ($SortReplayVpl -and !$RestoreReplayComputeState) { throw 'SortReplayVpl requires RestoreReplayComputeState.' }
if ($IsolateReplayShadowSampler -and !$TraceReplayWork) { throw 'IsolateReplayShadowSampler requires TraceReplayWork.' }
if (Test-Path -LiteralPath $journalPath) { throw 'A recovery journal exists. Run -Action Restore first.' }
if (Get-Process grid2,grid2_avx -ErrorAction SilentlyContinue) { throw 'Close the existing GRID 2 session first.' }
if (((Get-Item -LiteralPath $game).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Linked game root is not supported.' }
. (Join-Path $PSScriptRoot 'Game-Executable.ps1')
$expected=Get-Grid2ExecutableHash (Join-Path $game 'grid2_avx.exe')
foreach ($name in $allowed + 'dxgi.dll') { if (Test-Path -LiteralPath (Join-Path $game $name)) { throw "Existing $name will not be overwritten." } }
$proxy=Get-Grid2Proxy $root
if($DiagnosticProxy) {
    # Also the bounded unattended background-play probe (custom-track AI laps).
    $unattendedBackgroundProbe=$RuntimeSession -and $PlayerControlOnly -and !$UntilExit -and $BackgroundPlay -eq 'Suppress' -and $PlayerControlProbe -eq 'Off'
    if(!$FlickerDiagnostic -and !$ChaseCameraObserver -and !$ChaseFreeLook -and $CockpitTextures -eq 'Off' -and !$unattendedBackgroundProbe) { throw 'A diagnostic proxy override requires FlickerDiagnostic, ChaseCameraObserver, ChaseFreeLook, CockpitTextures or an unattended background-play probe.' }
    $proxy=(Resolve-Path -LiteralPath $DiagnosticProxy).Path
}
if($FlickerDiagnostic -and (!$RuntimeSession -or !$ReplayStereo)) { throw 'Flicker capture requires the stereo runtime.' }
if($AutoCaptureFlicker -and (!$FlickerDiagnostic -or $UntilExit -or !$selectedSession -or $selectedSession.control -ne 'ai' -or $selectedSession.selection.mode -notin @('attract','benchmark') -or $RunKind -ne 'Probe')) { throw 'Automatic flicker capture requires a bounded stereo diagnostic with selected AI playback.' }
if (!(Test-Path -LiteralPath $proxy)) { throw 'Build the proxy first.' }
. (Join-Path $PSScriptRoot 'User-Session.ps1')
. (Join-Path $PSScriptRoot 'Profiles.ps1')
$career=Get-LaunchProfile -Root $root -Id $CareerProfile
if($career.id -ne 'current') {
    if($ProxyMode -ne 'Active') { throw 'Managed careers require the active save provider.' }
    $proxy=Get-CareerProfileProxy -Root $root -BaseProxy $proxy
    $binary=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy))
    if(!$binary.Contains('GRID2VR_PROFILE_STORAGE_V1')) { throw 'This native build does not support separate careers. Rebuild before launching.' }
}
if($CockpitTextures -ne 'Off') {
    if($ProxyMode -ne 'Active') { throw 'Cockpit texture diagnostics require the active proxy.' }
    $focusBinary=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy))
    if(!$focusBinary.Contains('GRID2VR_COCKPIT_TEXTURES_V1')) { throw 'This native build does not support the Cockpit texture pack. Rebuild before launching.' }
}
$run=if($RunLogDirectory){Get-Grid2LogDirectory $root $RunLogDirectory}else{New-Grid2LogDirectory $root}
if($headsetResolution) { Assert-HeadsetResolutionProxy $proxy }
if($dlcCockpit.cars.Count) { Assert-DlcCockpitProxy $proxy ([bool]$PlayerControlOnly) ($NormalLaunch -and !$OnlineLaunch) }
if(Test-Path -LiteralPath (Join-Path $run 'session.json')) { throw 'Diagnostic run already exists; retained its logs.' }
$inGameSeatRequested=$false
if($RuntimeSession -and $UntilExit -and $CockpitMode -ne 'Off' -and !$OnlineLaunch) {
    . (Join-Path $PSScriptRoot 'Seat-Session.ps1')
    $seatSession=New-SeatSessionRequest $root $run ([bool]$PlayerControlOnly) (!$PlayerControlOnly -or [bool]$DesktopSeatPosition) $DesktopCockpitFov ($CockpitMode -eq 'HideDriver')
    $inGameSeatRequested=[bool]$seatSession.enabled
    if($inGameSeatRequested -and ![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy)).Contains('grid2vr-seat-menu-v1')) { throw 'This renderer does not support in-game seat adjustment. Update GRID2VR or disable the in-game seat tool in Controls > Seat.' }
    if($seatSession.panelInput -and ![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy)).Contains('grid2vr-seat-panel-input-v1')) { throw 'This renderer opens the seat panel with Tab only. Update GRID2VR, or go back to Tab in Cockpit > Seat position.' }
    if($inGameSeatRequested -and $NormalLaunch) {
        if(![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy)).Contains('grid2vr-seat-native-menus-v1')) { throw 'This renderer does not support seat adjustment in Normal launch. Update GRID2VR or disable the in-game seat tool in Controls > Seat.' }
        [IO.File]::WriteAllText((Join-Path $run 'seat-native-menus.request'),"grid2vr-seat-native-menus-v1`n",[Text.Encoding]::ASCII)
    }
}
$drivingControlsReceipt=Save-DrivingControls $validatedDrivingControls $run
# Practice/Race skip Press Start; in Normal it finds no preset for many wheels.
# The native claim only fills a keyboard-only profile map in either case.
$deviceClaimWritten=[bool]($deviceClaimRequest -and ($SessionDirectory -or $NormalLaunch))
if($deviceClaimWritten) { [IO.File]::WriteAllText((Join-Path $run 'device-claim.request'),$deviceClaimRequest,[Text.Encoding]::ASCII) }
if ($selectedSession) {
    # Freeze a private XML copy for this run. The backend rejects changed inputs,
    # linked paths and existing output. GRID 2 receives an owned relative filename.
    $staged=& $PythonPath (Join-Path $PSScriptRoot 'session_config.py') --game-root $game stage --session $SessionDirectory --run-directory $run
    if ($LASTEXITCODE) { throw 'Selected session staging failed; nothing deployed.' }
    $selectedSession=$staged | ConvertFrom-Json
    $selectedSession | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'selected-session.json') -Encoding utf8
}
$launchPlan=Get-Grid2LaunchPlan -Game $game -Backend $launchBackend -NormalLaunch:$NormalLaunch -SelectedSession $selectedSession -CareerProfile $career.id
if($ProxyMode -eq 'Active') {
    # Windows' "prefer system32 images" rule passes from Steam (or this process) to
    # GRID 2, which would then run on Windows' d3d11.dll. Refuse before deploying.
    $imageLoadBlock=$null
    try { $imageLoadBlock=Get-PreferSystem32LaunchBlock $launchBackend $game (Get-Grid2SteamRoot) } catch { Write-Warning "Image-load rule check unavailable: $_" }
    [IO.File]::WriteAllText((Join-Path $run 'image-load-preflight.json'),([ordered]@{schema=1;blocked=$null -ne $imageLoadBlock;block=$imageLoadBlock} | ConvertTo-Json -Depth 3),[Text.UTF8Encoding]::new($false))
    if($imageLoadBlock) { throw "$(Get-PreferSystem32LaunchMessage $imageLoadBlock) Evidence: $run" }
}
if ($RuntimeSession) { [IO.File]::WriteAllText((Join-Path $run 'runtime-session.request'),'Sustained same-frame stereo with explicit suspension and bounded logs; guarded experimental runtime.') }
if($dlcCockpit.cars.Count) { [IO.File]::WriteAllText((Join-Path $run 'dlc-cockpit.request'),$dlcCockpit.text,[Text.Encoding]::ASCII) }
if($CockpitTextures -ne 'Off') { [IO.File]::WriteAllText((Join-Path $run 'cockpit-textures.request'),$CockpitTextures,[Text.Encoding]::ASCII) }
if ($DiagnosticLogging -or !$UntilExit) { [IO.File]::WriteAllText((Join-Path $run 'diagnostic-logging.request'),'Enable additional bounded troubleshooting details; never disable recovery receipts.') }
if($NormalLaunch) {
    $entry=if($OnlineLaunch){'Native menus; no selected-session flow or configuration.'}else{"grid2vr-offline-normal-v2`n"}
    [IO.File]::WriteAllText((Join-Path $run 'normal-launch.request'),$entry,[Text.Encoding]::ASCII)
}
if($selectedSession -and $selectedSession.selection.mode -eq 'race') { [IO.File]::WriteAllText((Join-Path $run 'race-launch.request'),'Selected human race with AI opponents.') }
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and !$VrReplayCameras) { [IO.File]::WriteAllText((Join-Path $run 'flat-replays.request'),'Use the shared screen for native replay cameras.') }
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and !$VrGarageMenus) { [IO.File]::WriteAllText((Join-Path $run 'flat-garage.request'),'Use the shared screen for the native garage menus.') }
if($FrontendSceneAudit) { [IO.File]::WriteAllText((Join-Path $run 'frontend-scene-audit.request'),'Bounded passive frontend scene audit.') }
if($ExposureAudit) { [IO.File]::WriteAllText((Join-Path $run 'exposure-audit.request'),'At most 600 luminance/constant rows; no full-size images.') }
if(!$PlayerControlOnly -and $CockpitMode -ne 'Off' -and !$NativeCockpitExposure) { [IO.File]::WriteAllText((Join-Path $run 'cockpit-exposure.request'),'Retain the authored exposure ceiling in the exact cockpit camera only.') }
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and !$NativeImpactEffect) { [IO.File]::WriteAllText((Join-Path $run 'impact-interference.request'),'Hide the flat impact interference glitch in VR; the game shader takes its pass-through branch.') }
# Launcher Force Feedback override, every runtime mode: strength, wheel weight and effects in percent.
if($RuntimeSession -and $ForceFeedback) {
    $ffb=@($ForceFeedback.Split(',') | ForEach-Object { [int]$_ })
    if($ffb[0] -gt 100 -or $ffb[1] -lt 1 -or $ffb[1] -gt 100 -or $ffb[2] -gt 100) { throw 'Force feedback settings must be strength 0-100, wheel weight 1-100 and effects 0-100 percent.' }
    [IO.File]::WriteAllText((Join-Path $run 'force-feedback.request'),($ffb -join ' '),[Text.Encoding]::ASCII)
}
# Launcher Controller rumble, every runtime mode: strength, engine and braking percent, and the
# motion telemetry port and owner when engine or braking rumble is on (controller_rumble.h).
if($RuntimeSession -and $Rumble) {
    $rumbleParts=$Rumble.Split(',')
    $rumbleValues=@($rumbleParts[0..2] | ForEach-Object { [int]$_ })
    if($rumbleValues[0] -lt 100 -or $rumbleValues[0] -gt 400 -or $rumbleValues[1] -gt 100 -or $rumbleValues[2] -gt 100) { throw 'Controller rumble settings must be strength 100-400 and engine and braking 0-100 percent.' }
    if($rumbleParts.Count -eq 5) {
        $rumblePort=[int]$rumbleParts[3]
        if($rumblePort -lt 1 -or $rumblePort -gt 65535) { throw 'Controller rumble telemetry port must be 1-65535.' }
        $rumbleValues+=@($rumblePort,$rumbleParts[4])
    } elseif($rumbleValues[1] -or $rumbleValues[2]) { throw 'Engine and braking rumble need a motion telemetry port.' }
    [IO.File]::WriteAllText((Join-Path $run 'rumble.request'),($rumbleValues -join ' '),[Text.Encoding]::ASCII)
}
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly) { [IO.File]::WriteAllText((Join-Path $run 'floor-reflection.request'),'Remove the garage floor reflection in VR; it is drawn for the game camera, not the posed eye.') }
# Launcher "Hide lens dust" (off by default): the screen-fixed dirty-lens layer is head-locked in VR.
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and $HideLensDust) { [IO.File]::WriteAllText((Join-Path $run 'lens-dust.request'),'Hide the head-locked lens dust layer in VR.') }
# VR pre-race/replay shots use a 5 cm near plane instead of 0.2 m. Not online: the race-start signal there is unverified.
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and !$OnlineLaunch) { [IO.File]::WriteAllText((Join-Path $run 'intro-near-plane.request'),'Use a 5 cm near plane for VR pre-race and replay shots so the ground is not cut away.') }
if ($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly) {
    $hudRequest=$HudDistance.ToString([Globalization.CultureInfo]::InvariantCulture)+" $HudFollowView $HudHiddenElements"
    if($HudPlacement -and $HudPlacement -ne '100,0,0') {
        $hudValues=@($HudPlacement -split ',' | ForEach-Object { [int]$_ })
        if($hudValues[0] -lt 50 -or $hudValues[0] -gt 200 -or $hudValues[0] % 5 -or [Math]::Abs($hudValues[1]) -gt 30 -or [Math]::Abs($hudValues[2]) -gt 30) { throw 'HUD size must be 50-200% in 5% steps, and height and sideways within 30 degrees.' }
        if(![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy)).Contains('grid2vr-hud-commit-v1')) { throw 'This renderer does not support HUD size and position. Update GRID2VR or restore the HUD in VR defaults in Cockpit.' }
        $hudRequest+=' '+$HudPlacement.Replace(',',' ') # Not from the numbers: some languages write another minus sign.
    }
    [IO.File]::WriteAllText((Join-Path $run 'vr-hud.request'),$hudRequest,[Text.Encoding]::ASCII)
}
# Like the seat tool, only for local races: online keeps the game's own animation.
if($RuntimeSession -and $WheelRotation -and !$OnlineLaunch) {
    if(![Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($proxy)).Contains('grid2vr-wheel-rotation-v1')) { throw 'This renderer cannot turn the cockpit wheel with yours. Update GRID2VR or turn off Turn the wheel in the car with mine in Cockpit.' }
    [IO.File]::WriteAllText((Join-Path $run 'wheel-rotation.request'),"grid2vr-wheel-rotation-v1 $WheelRotation`n",[Text.Encoding]::ASCII)
}
if ($PerformanceDisplay) {
    [IO.File]::WriteAllText((Join-Path $run 'performance-display.request'),'Show submitted app FPS and adapter-wide GPU usage in VR; unavailable readings remain N/A.')
    if (!$PerformanceFollowView) { [IO.File]::WriteAllText((Join-Path $run 'performance-display-fixed.request'),'Fixed level panel below the recentered forward view.') }
}
if ($MsaaAudit) { [IO.File]::WriteAllText((Join-Path $run 'msaa-audit.request'),'Bounded read-only D3D texture allocation audit; no native parser hook.') }
if ($SceneWidth) { [IO.File]::WriteAllText((Join-Path $run 'scene-size.request'),"$SceneWidth $SceneHeight",[Text.Encoding]::ASCII) }
if ($FlickerDiagnostic) { [IO.File]::WriteAllText((Join-Path $run 'flicker-diagnostic.request'),'Opt-in, one bounded passive capture burst; no graphics settings changes.') }
if ($AutoCaptureFlicker -or $HeadsetVisibilityCandidate) { [IO.File]::WriteAllText((Join-Path $run 'flicker-compact.request'),'Keep object fields, PS CB5, streams and pipeline state; omit redundant whole-buffer stamps.') }
if ($AutoCaptureFlicker) { [IO.File]::WriteAllText((Join-Path $run 'flicker-watch.request'),'After the eight-scene burst, observe 180 moving scenes with bounded nonblocking draw queries.') }
if ($FlickerSignTarget) { [IO.File]::WriteAllText((Join-Path $run 'flicker-sign-target.request'),'After the automatic capture request, wait for the verified CPU sign placement before arming the eight-scene burst.') }
if ($NativeVisibilityControl) { [IO.File]::WriteAllText((Join-Path $run 'native-visibility-control.request'),'Diagnostic comparison only: retain the native visibility volume while preserving same-frame eye replay and restoration guards. Bounded unattended simulated AI capture only; not a launcher setting.') }
if ($TrackedVisibility -and $env:GRID2VR_ALL_ROTATION_VISIBILITY -ne '1') { [IO.File]::WriteAllText((Join-Path $run 'tracked-visibility.request'),'Isolated candidate: enclose the current frozen eye frusta before preparation. Original native corners are not included; not a launcher default.') }
if ($HeadsetVisibilityCandidate) { [IO.File]::WriteAllText((Join-Path $run 'headset-visibility-candidate.request'),'Isolated live OpenXR candidate: frozen tracked eyes, qualified native capacities, existing recenter/suspension. No automatic raw capture.') }
if ($MirrorPreview) { [IO.File]::WriteAllText((Join-Path $run 'mirror-preview.request'),'Diagnostic only: mirror this frame completed left eye onto a matching native backbuffer. No stale frame, scaling or colour conversion.') }
if ($VisibilityCapture) { [IO.File]::WriteAllText((Join-Path $run 'flicker-visibility-only.request'),'Diagnostic only: count draws and retain visibility geometry and complete image triples; omit per-draw payloads.') }
if ($InstanceCapacity -ne 'Off') { [IO.File]::WriteAllText((Join-Path $run 'instance-capacity-observe.request'),'Read-only D3D buffer creation and native frame demand; no early native code hooks.') }
if ($InstanceCapacity -eq 'Expand') { [IO.File]::WriteAllText((Join-Path $run 'instance-capacity-expanded.request'),'Require the native high-profile capacity candidate before stereo.') }
if ($AutoCaptureFlicker -and $RecordedViewsFile -and !$XrProjection -and !$XrSessionProbe) {
    [IO.File]::WriteAllText((Join-Path $run 'flicker-unattended.request'),'Selected AI playback with recorded views: allow visible, unminimized background rendering without input automation.')
}
if ($RuntimeSession -and $XrProjection) { [IO.File]::WriteAllText((Join-Path $run 'runtime-recenter-key.txt'),"$RecenterKey $RecenterModifiers") }
if ($RuntimeSession -and $XrProjection -and $RecenterTilt) { [IO.File]::WriteAllText((Join-Path $run 'runtime-recenter-tilt.request'),'') }
if ($PlayerControlProbe -ne 'Off') { [IO.File]::WriteAllText((Join-Path $run 'player-control.request'),$PlayerControlProbe.ToLowerInvariant()) }
if ($BackgroundPlay -ne 'Off') { [IO.File]::WriteAllText((Join-Path $run 'background-play.request'),$BackgroundPlay.ToLowerInvariant()) }
if($ChaseCameraObserver) { [IO.File]::WriteAllText((Join-Path $run 'chase-camera-observer.request'),"observe-v1`n") }
if($RuntimeSession -and !$ChaseCameraObserver) { [IO.File]::WriteAllText((Join-Path $run 'chase-camera.request'),$chase.text,[Text.Encoding]::ASCII) }
if ($RunKind -eq 'Probe' -and !$RuntimeSession) {
    [IO.File]::WriteAllText((Join-Path $run 'short-probe.request'),'Signal after the first bounded capture window; this does not establish diagnostic success.')
}
if ($EngineTrace) {
    if ($ProxyMode -ne 'Active') { throw 'EngineTrace requires the active diagnostic proxy.' }
    [IO.File]::WriteAllText((Join-Path $run 'engine-trace.request'),'Observational engine trace; forward each call once.')
}
if ($CaptureStageTargets) {
    [IO.File]::WriteAllText((Join-Path $run 'stage-target-capture.request'),'Experimental passive render-target readback; requires runtime validation.')
}
if ($TraceSceneBoundary) {
    [IO.File]::WriteAllText((Join-Path $run 'scene-boundary-trace.request'),'Observe complete-scene arguments and return.')
}
if ($TraceVisibility) {
    [IO.File]::WriteAllText((Join-Path $run 'visibility-trace.request'),'Observe native visibility volume, camera and consumer.')
}
if ($ExpandVisibility) { [IO.File]::WriteAllText((Join-Path $run 'expand-visibility.request'),'Guarded bounded all-direction visibility-volume experiment; restore after each scene pair.') }
if ($ReplayOnce) { [IO.File]::WriteAllText((Join-Path $run 'replay-once.request'),'One guarded identical-view complete-scene replay; experimental, not stereo.') }
if ($ReplayEyeOffset) { [IO.File]::WriteAllText((Join-Path $run 'eye-offset.request'),'One translated geometry view at +0.064 native world units, within the same frame. Not calibrated stereo or headset output.') }
if ($ReplayEyeFrames -gt 1) {
    [IO.File]::WriteAllText((Join-Path $run 'eye-sequence.request'),[string]$ReplayEyeFrames)
    [IO.File]::WriteAllText((Join-Path $run 'eye-ao-audit.request'),'Exact GPU handoff hashes for the first and last two pairs, plus final color ownership hashes. No additional raw capture files.')
    [IO.File]::WriteAllText((Join-Path $run 'eye-camera-history.request'),'Use the exact preceding rendered eye VP after the first bootstrap pair.')
}
if ($ReplayEyeYawDegrees -ne 0) { [IO.File]::WriteAllText((Join-Path $run 'eye-yaw.request'),[string]$ReplayEyeYawDegrees) }
if ($ReplayAsymmetricFov) { [IO.File]::WriteAllText((Join-Path $run 'eye-asymmetric-fov.request'),'Fixed diagnostic tangents: left=-1 right=.8 down=-.7 up=.6. Preserve native clip terms; not headset FOV or culling acceptance.') }
if ($ReplayFullPose) { [IO.File]::WriteAllText((Join-Path $run 'eye-pose.request'),'0.1 0.2 0.05 0.973396116 0.05 0.03 -0.02') }
if ($ReplayStereo) { [IO.File]::WriteAllText((Join-Path $run 'stereo-eyes.request'),'Center plus two same-frame posed geometry eyes, separation .064 native units; independent eye history and mirrored lateral FOV. Not calibrated headset output.') }
if ($CompactStereoTrace) { [IO.File]::WriteAllText((Join-Path $run 'compact-stereo.request'),'Keep first-scene GPU camera buffers and fresh-color seeds, first/last eye images, sampled AO hashes, and all CPU/state-restoration checks. Omit full mesh/texture/draw readbacks.') }
if ($CompactStereoTrace -and !$RuntimeSession) { [IO.File]::WriteAllText((Join-Path $run 'packed-snapshots.request'),'Pack unchanged bounded CPU snapshot bytes while rendering; unpack after recovery before independent analysis.') }
if ($ProfileReplay) { [IO.File]::WriteAllText((Join-Path $run 'profile-replay.request'),'CPU wall-time buckets, inclusive of nested scopes; driver timing includes CPU waits and is not GPU time.') }
if ($XrSessionProbe) { [IO.File]::WriteAllText((Join-Path $run 'xr-session.request'),$runtimeInfo.manifest,[Text.UTF8Encoding]::new($false)) }
if ($DefaultOpenXrRuntime) { [IO.File]::WriteAllText((Join-Path $run 'xr-default-runtime.request'),'Default',[Text.UTF8Encoding]::new($false)) }
# Peak yaw 25 and pitch 8 degrees, 8 s period: a moderate look-around (about 20 degrees/s at most).
if ($HeadMotion) { [IO.File]::WriteAllText((Join-Path $run 'head-motion.request'),'25 8 8',[Text.UTF8Encoding]::new($false)) }
# Steam may start GRID 2 without launcher variables; the renderer sets these around xrCreateInstance.
if ($XrLayerBypass.Count) { [IO.File]::WriteAllText((Join-Path $run 'xr-layer-bypass.request'),($XrLayerBypass -join "`n"),[Text.UTF8Encoding]::new($false)) }
# Diagnostic only: the xr-sim test runtime's control folder, from the worker's own environment.
if ($XrSessionProbe -and $DefaultOpenXrRuntime -and $env:XRSIM_DIR) {
    if (![IO.Path]::IsPathFullyQualified($env:XRSIM_DIR) -or $env:XRSIM_DIR.Length -gt 200) { throw 'XRSIM_DIR must be an absolute path of at most 200 characters.' }
    [IO.File]::WriteAllText((Join-Path $run 'xrsim-dir.request'),$env:XRSIM_DIR,[Text.UTF8Encoding]::new($false))
}
# Diagnostic comparison only: keep GRID 2's lens flares for this session.
if ($env:GRID2VR_MIRROR_SOURCE_PROBE -in '1','dump') { [IO.File]::WriteAllText((Join-Path $run 'mirror-source.request'),'Diagnostic: blank one car reflection input per phase.',[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_MIRROR_SOURCE_PROBE -eq 'dump') { [IO.File]::WriteAllText((Join-Path $run 'mirror-source-dump.request'),'Diagnostic: read the car reflection cube back once; no binding changes.',[Text.UTF8Encoding]::new($false)) }
if ($RuntimeSession -and $env:GRID2VR_EARLY_BACKGROUND_STEREO -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'early-background-stereo.request'),'Diagnostic (xr-sim): a visible background window may start stereo before local-race readiness, so pre-race shots render in 3D.',[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_SKIP_LEFT_REPLAY_DRAWS -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'skip-left-replay-draws.request'),'Diagnostic: skip left replay driver draws (cost floor).',[Text.UTF8Encoding]::new($false)) }
# Rear-view mirrors (launcher option, ProJict 18da44dc): an extra rear camera replay shown in the
# cockpit mirrors. The renderer engages it only with the native left eye in replace mode.
# GRID2VR_REAR_MIRROR_POSE ('pose <yaw> <right> <up> <back>') is a diagnostic override only.
if($RuntimeSession -and $ReplayStereo -and !$PlayerControlOnly -and ($RearMirrors -or $env:GRID2VR_REAR_MIRROR -eq '1')) { [IO.File]::WriteAllText((Join-Path $run 'rear-mirror.request'),$(if($env:GRID2VR_REAR_MIRROR_POSE){$env:GRID2VR_REAR_MIRROR_POSE}else{'Optional rear-view mirrors: rear camera replay shown in the cockpit mirrors.'}),[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_MIRROR_BISECT -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'mirror-bisect.request'),'Diagnostic: number car reflection draws and blank them by bit.',[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_INSTANCE_USE -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'instance-use.request'),'Diagnostic: per-frame instance-lane fill and map modes (about 2 ms/frame).',[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_REAR_MIRROR_DEBUG -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'rear-mirror-debug.request'),'Diagnostic: mirror zone colours and per-mirror centres.',[Text.UTF8Encoding]::new($false)) }
if ($env:GRID2VR_NATIVE_LENS_FLARE -eq '1') { [IO.File]::WriteAllText((Join-Path $run 'native-lens-flare.request'),'Keep native lens flare ghosts.',[Text.UTF8Encoding]::new($false)) }
if ($RecordedViewsFile) { [IO.File]::Copy((Get-Item -LiteralPath $RecordedViewsFile).FullName,(Join-Path $run 'recorded-views.request'),$false) }
if ($XrProjection) {
    . (Join-Path $PSScriptRoot 'Headset-Settings.ps1')
    if($headsetResolution) {
        Write-HeadsetResolutionRequests $run $HeadsetWidth $HeadsetHeight $VrRenderScale $VrFieldOfView $VrFieldOfViewCrop
    } else { Write-HeadsetRequest (Join-Path $run 'xr-projection.request') $HeadsetScale }
}
if ($WaitForStereoStart) { [IO.File]::WriteAllText((Join-Path $run 'wait-stereo-start.request'),'Initialize and warm up first. Require a fresh stereo-start.request after manual unpaused-game confirmation before arming stereo. No input or focus automation.') }
if ($DisableMotionBlur) { [IO.File]::WriteAllText((Join-Path $run 'disable-motion-blur.request'),'Known final shaders only: zero the two velocity scale values in an owned CB0 copy; restore the original binding after each draw.') }
if ($ScreenUiStereo) { [IO.File]::WriteAllText((Join-Path $run 'screen-ui-stereo.request'),'Candidate: verified screen UI shaders and exact native UI cameras only. Align XY to a shared plane; restore original CB and clipping after each draw.') }
if ($NativeLeftEye -ne 'Off') { [IO.File]::WriteAllText((Join-Path $run 'native-left-eye.request'),$NativeLeftEye.ToLowerInvariant()+"`nCandidate: render the native pass as the left eye from Prepare to scene completion; replays are posed relative to it. Compare keeps both replays; replace skips the left replay.") }
if ($SponsorDepthBias) { [IO.File]::WriteAllText((Join-Path $run 'sponsor-depth-bias.request'),'') }
# Experimental: VR cockpit near plane 2 cm -> 10 cm while driving, with depth clamping so the
# roof stays drawn (engine CockpitNearPlane + DepthClamp; receipt cockpit-near-plane.json).
if ($CockpitDepthPrecision -and $RuntimeSession) { [IO.File]::WriteAllText((Join-Path $run 'cockpit-near-plane.request'),"0.1`nExperimental: 10 cm VR cockpit near plane while driving, nearer geometry depth-clamped.") }
if ($WaitForClipTransition) { [IO.File]::WriteAllText((Join-Path $run 'wait-clip-transition.request'),'Arm after an observed native .1 or .2 / 15000 to .2 / 100 main-camera transition. Timeout remains unchanged; acceptance requires a changed captured frame and its following eye history.') }
if ($TraceReplayWork) { [IO.File]::WriteAllText((Join-Path $run 'replay-work.request'),'Bounded mapped-buffer trace, source-format captures and prepared-list snapshots for the first original/replay pair.') }
if ($TraceReplaySamples) { [IO.File]::WriteAllText((Join-Path $run 'replay-samples.request'),'Focus color captures on the first PS 922a49bc5dcd4775 draw and preserve exact RGB10A2 MSAA samples before and after it. Retain scene/producer checkpoints.') }
if ($VerifyFreshReplayColor) { [IO.File]::WriteAllText((Join-Path $run 'fresh-replay-color.request'),'Seed the guarded first single-sample main-color draw with magenta in the original pass and green in replay. Require exact seed readbacks and final-image equality to prove fresh output.') }
if ($VerifyFreshReplayColor) { [IO.File]::WriteAllText((Join-Path $run 'fresh-color-identity.request'),'The first native camera/sky material and target must match across center, left and right; never skip an earlier color draw.') }
if ($RepeatAoDraw) { [IO.File]::WriteAllText((Join-Path $run 'repeat-ao.request'),'Repeat the first exactly identified AO draw immediately from its saved incoming target; retain the native completed output and restore it afterward. Diagnostic only.') }
if ($RepeatShadowDraw) { [IO.File]::WriteAllText((Join-Path $run 'repeat-shadow.request'),'Repeat the exactly identified shadow-mask draw immediately from its saved incoming color target; refuse depth/stencil writes and restore the original color result afterward. Diagnostic only.') }
if ($NormalizeShadowBindings) { [IO.File]::WriteAllText((Join-Path $run 'normalize-shadow-bindings.request'),'Temporarily clear unused PS texture slots 5-127 and sampler slots 7-15 for the exact shadow-mask shader in both passes. Restore every binding after the native draw. Diagnostic only.') }
if ($IsolateReplayModels) { [IO.File]::WriteAllText((Join-Path $run 'isolate-models.request'),'Causal experiment: one identified shader uses the original model input for matching replay draws. Not a simulation-isolation or stereo implementation.') }
if ($RestoreReplayComputeState) { [IO.File]::WriteAllText((Join-Path $run 'restore-compute-state.request'),'Restore incoming compute counter/sampler bindings and guarded AO scratch contents for one replay; restore the completed bindings and scratch contents afterward.') }
if ($SortReplayVpl) { [IO.File]::WriteAllText((Join-Path $run 'sort-vpl.request'),'Sort active VPL indices independently after each native light-culling dispatch; preserve membership, terminator and unused tail.') }
if ($IsolateReplayShadowSampler) { [IO.File]::WriteAllText((Join-Path $run 'isolate-shadow-sampler.request'),'Use the original sampler 6 only for the matching guarded shadow-mask draw; restore the native replay binding immediately afterward.') }
if ($IsolateReplayShadowSampler) { [IO.File]::WriteAllText((Join-Path $run 'shadow-pass-identity.request'),'Match the unique shader-guarded shadow draw by target, depth, quad binding, layout, viewport, used resources and samplers 1-5; draw ordinal is recorded only.') }
# Retain the exact tested DLL so a later rebuild does not erase the control.
$proxySnapshot=Join-Path $run 'diagnostic-proxy.dll'
[IO.File]::Copy($proxy,$proxySnapshot,$false)
$proxyHash=(Get-FileHash -LiteralPath $proxySnapshot).Hash
if ((Get-FileHash -LiteralPath $proxy).Hash -ne $proxyHash) { throw 'Proxy changed while preparing deployment.' }
$marker=Join-Path $run 'GRID2VR.diagnostic-session'
Write-ProfileStorageRequest -Profile $career -Run $run
if ($ProxyMode -eq 'Active') { [IO.File]::WriteAllText($marker,"GRID2VR_DIAGNOSTIC_V1`n$run`n",[Text.UTF8Encoding]::new($false)) }
$entries=@(@{name='d3d11.dll';source=$proxySnapshot;sha256=$proxyHash})
if ($ProxyMode -eq 'Active') { $entries+=@{name='GRID2VR.diagnostic-session';source=$marker;sha256=(Get-FileHash -LiteralPath $marker).Hash} }
if ($selectedSession) {
    if ($selectedSession.nativeConfigurationName -cne 'GRID2VR.session.xml' -or
        (Get-FileHash -LiteralPath $selectedSession.configuration).Hash -ne $selectedSession.configurationSha256) { throw 'Selected configuration deployment differs.' }
    $entries+=@{name='GRID2VR.session.xml';source=$selectedSession.configuration;sha256=$selectedSession.configurationSha256}
}
# Persist ownership before copying, so recovery works after interrupted deployment.
$practiceFlow=$null
if($selectedSession -and $selectedSession.control -eq 'human') { $practiceFlow=New-PracticeFlowDeployment $game $run }
# Only a claimed DirectInput wheel without a shipped preset gets a session preset,
# and only in selected Practice/Race sessions, which never save the career.
# Normal and Online launches never do: GRID 2 drops an online race when its loaded
# presets differ from stock (ProJict 1d47bf5c), and it stops autosaving the career
# while input/paths.xml is modified (ProJict 9214d7e0, GitHub #4). The launcher
# bindings still drive, and the claim falls back to the stock generic preset.
$devicePreset=if($deviceClaimWritten -and !$NormalLaunch){New-DevicePresetDeployment $game $run $deviceClaimRequest $validatedDrivingControls}else{$null}
$startupMovies=$null # Retain the journal field for recovery of older deployments.
$nativeStartup=if($SkipIntro) { Write-NativeStartupRequest $game $run } else { $null }
$cinemaMatte=$null
if($RemoveCinemaMatte) { $cinemaMatte=New-CinemaMatteDeployment $game $run }
$cockpitCamera=$null
if($CockpitS2000 -ne 'Off') { $cockpitCamera=New-CockpitCameraDeployment $game $run $CockpitS2000 $root }
if($cockpitAssets.Count) {
    $cockpitAssets=@(New-CockpitAssetsDeployment $game $run $root $cockpitAssets)
}
$instanceDeployment=$null
if($InstanceCapacity -eq 'Expand') {
    $converter=Get-Grid2Converter $root
    & $PythonPath (Join-Path $PSScriptRoot 'instance_capacity_config.py') --game-root $game --output (Join-Path $run 'instance-capacity-prepared') --converter $converter
    if($LASTEXITCODE) { throw 'Native capacity configuration preparation failed; nothing deployed.' }
    $instanceDeployment=New-InstanceCapacityDeployment $game $run
}
@{gameRoot=$game;run=$run;files=$entries;practiceFlow=$practiceFlow;devicePreset=$devicePreset;startupMovies=$startupMovies;cinemaMatte=$cinemaMatte;cockpitCamera=$cockpitCamera;cockpitAssets=$cockpitAssets;instanceCapacity=$instanceDeployment} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $journalPath
$receipt=[ordered]@{startedUtc=[DateTime]::UtcNow.ToString('o');runKind=$RunKind;timeoutSeconds=$TimeoutSeconds;captureAfterSeconds=$CaptureAfterSeconds;proxyMode=$ProxyMode;engineTrace=[bool]$EngineTrace;captureStageTargets=[bool]$CaptureStageTargets;traceSceneBoundary=[bool]$TraceSceneBoundary;replayOnce=[bool]$ReplayOnce;executableSha256=$expected;executableBuild='grid2-avx-1.0.85.8679';proxySha256=$entries[0].sha256;processes=@();terminatedOwnedProcessIds=@();result='prepared';uiAutomation=$false}
$receipt.vrHud=@{enabled=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly);distance=$HudDistance;followView=[bool]$HudFollowView;hiddenElements=$HudHiddenElements;placement=$HudPlacement}
$receipt.wheelRotation=if($RuntimeSession -and !$OnlineLaunch){$WheelRotation}else{0}
$receipt.performanceDisplay=[bool]$PerformanceDisplay
$receipt.performanceFollowView=[bool]$PerformanceFollowView
$receipt.career=$career
$receipt.traceVisibility=[bool]$TraceVisibility
$receipt.expandVisibility=[bool]$ExpandVisibility
$receipt.runtimeSession=[bool]$RuntimeSession
$receipt.skipIntro=[bool]$SkipIntro
$receipt.nativeStartup=$nativeStartup
$receipt.cockpitCamera=$cockpitCamera
$receipt.cockpitAssets=$cockpitAssets
$receipt.cockpitMode=$CockpitMode
$receipt.cockpitTextures=$CockpitTextures
$receipt.cockpitModeRequested=$cockpitModeRequested
$receipt.cockpitApplied=($cockpitAssets.Count -gt 0 -or $dlcCockpit.cars.Count -gt 0)
$receipt.dlcCockpit=$dlcCockpit
$receipt.cockpitExposureLimit=(!$PlayerControlOnly -and $CockpitMode -ne 'Off' -and !$NativeCockpitExposure)
$receipt.desktopSeatPositionRequested=[bool]$DesktopSeatPosition
$receipt.desktopCockpitFov=$DesktopCockpitFov
$receipt.inGameSeatRequested=$inGameSeatRequested
$receipt.hideImpactGlitch=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly -and !$NativeImpactEffect)
$receipt.hideFloorReflection=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly)
$receipt.hideLensDust=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly -and [bool]$HideLensDust)
$receipt.rearMirrors=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly -and [bool]$RearMirrors)
$receipt.introNearPlane=([bool]$RuntimeSession -and [bool]$ReplayStereo -and !$PlayerControlOnly -and !$OnlineLaunch)
$receipt.forceFeedback=if($RuntimeSession -and $ForceFeedback){$ForceFeedback}else{$null}
$receipt.rumble=if($RuntimeSession -and $Rumble){$Rumble}else{$null}
$receipt.exposureAudit=[bool]$ExposureAudit
$receipt.removeCinemaMatte=[bool]$RemoveCinemaMatte
$receipt.diagnosticLogging=[bool]$DiagnosticLogging
$receipt.drivingControls=$drivingControlsReceipt
$receipt.deviceClaim=if($deviceClaimWritten){$DeviceClaim}else{$null}
$receipt.devicePreset=$devicePreset
$receipt.msaaAudit=[bool]$MsaaAudit
$receipt.nativeSceneResolution=@{enabled=($SceneWidth -gt 0);width=$SceneWidth;height=$SceneHeight}
$receipt.flickerDiagnostic=[bool]$FlickerDiagnostic
$receipt.automaticFlicker=@{enabled=[bool]$AutoCaptureFlicker;afterPairs=$FlickerCaptureAfterPairs;requested=$false;outcome='not_requested';simulatedViews=[bool]$RecordedViewsFile;signTarget=[bool]$FlickerSignTarget;nativeVisibilityControl=[bool]$NativeVisibilityControl;trackedVisibility=[bool]$TrackedVisibility}
$receipt.automaticFlicker.mirrorPreview=[bool]$MirrorPreview
$receipt.automaticFlicker.visibilityCapture=[bool]$VisibilityCapture
$receipt.automaticFlicker.instanceCapacity=$InstanceCapacity
$receipt.automaticFlicker.observationSeconds=$FlickerObservationSeconds
if($FlickerObservationSeconds) { [IO.File]::WriteAllText((Join-Path $run 'flicker-observation.request'),"$FlickerObservationSeconds") }
$receipt.headsetVisibilityCandidate=[bool]$HeadsetVisibilityCandidate
$receipt.recenterKey=$RecenterKey
$receipt.recenterModifiers=$RecenterModifiers
$receipt.keepHorizonLevel=!$RecenterTilt
$receipt.untilExit=[bool]$UntilExit
$receipt.normalLaunch=[bool]$NormalLaunch
$receipt.onlineLaunch=[bool]$OnlineLaunch
$receipt.headMotion=[bool]$HeadMotion
$receipt.launch=$launchPlan
$receipt.vrReplayCameras=[bool]$VrReplayCameras
$receipt.vrGarageMenus=[bool]$VrGarageMenus
$receipt.frontendSceneAudit=[bool]$FrontendSceneAudit
$receipt.playerControlProbe=$PlayerControlProbe
$receipt.playerControlOnly=[bool]$PlayerControlOnly
$receipt.desktopBorderlessRequested=([bool]$RuntimeSession -and [bool]$UntilExit -and [bool]$PlayerControlOnly -and [bool]$DesktopBorderless)
$receipt.vrMirrorBorderlessRequested=[bool]$VrMirrorBorderless
$receipt.backgroundPlay=$BackgroundPlay
$receipt.chaseCameraObserver=[bool]$ChaseCameraObserver
$receipt.chaseCameraRequested=$chase.requested
if ($selectedSession) { $receipt.selectedSession=$selectedSession }
$before=@(Get-ChildItem -LiteralPath (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\GRID 2') -Recurse -File | ForEach-Object {@{path=$_.FullName;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
$receipt.traceReplayWork=[bool]$TraceReplayWork
$receipt.replayEyeOffset=[bool]$ReplayEyeOffset
$receipt.replayEyeFrames=$ReplayEyeFrames
$receipt.replayEyeYawDegrees=$ReplayEyeYawDegrees
$receipt.replayAsymmetricFov=[bool]$ReplayAsymmetricFov
$receipt.replayFullPose=[bool]$ReplayFullPose
$receipt.replayStereo=[bool]$ReplayStereo
$receipt.compactStereoTrace=[bool]$CompactStereoTrace
$receipt.xrSessionProbe=[bool]$XrSessionProbe
$receipt.xrProjection=[bool]$XrProjection
if ($XrProjection) { $receipt.headsetSettings=if($headsetResolution){$headsetResolution}else{Get-HeadsetSettings $HeadsetScale} }
$receipt.disableMotionBlur=[bool]$DisableMotionBlur
$receipt.screenUiStereo=[bool]$ScreenUiStereo
$receipt.nativeLeftEye=$NativeLeftEye
$receipt.sponsorDepthBias=[bool]$SponsorDepthBias
$receipt.cockpitDepthPrecision=([bool]$CockpitDepthPrecision -and [bool]$RuntimeSession)
if ($RecordedViewsFile) { $receipt.recordedViewsSha256=(Get-FileHash -LiteralPath (Join-Path $run 'recorded-views.request')).Hash }
if ($XrSessionProbe) { $receipt.xrRuntime=$runtimeInfo.name; $receipt.xrRuntimeManifest=$runtimeInfo.manifest; $receipt.xrLayerBypass=$XrLayerBypass }
if ($ReplayEyeOffset) { [IO.File]::WriteAllText((Join-Path $run 'eye-textures.request'),'Own two native geometry textures from one scene and verify their exact source hashes after restoration.') }
$receipt.waitForClipTransition=[bool]$WaitForClipTransition
$receipt.traceReplaySamples=[bool]$TraceReplaySamples
$receipt.verifyFreshReplayColor=[bool]$VerifyFreshReplayColor
$receipt.repeatAoDraw=[bool]$RepeatAoDraw
$receipt.repeatShadowDraw=[bool]$RepeatShadowDraw
$receipt.normalizeShadowBindings=[bool]$NormalizeShadowBindings
$receipt.isolateReplayModels=[bool]$IsolateReplayModels
$receipt.restoreReplayComputeState=[bool]$RestoreReplayComputeState
$receipt.sortReplayVpl=[bool]$SortReplayVpl
$receipt.isolateReplayShadowSampler=[bool]$IsolateReplayShadowSampler
$receipt.keepCaptures=[bool]$KeepCaptures
$timer=[Diagnostics.Stopwatch]::StartNew()
$seen=@{}; $handles=@{}; $captureTimes=if($RunKind -eq 'Probe'){@($CaptureAfterSeconds)}else{@($CaptureAfterSeconds,($CaptureAfterSeconds+30),($CaptureAfterSeconds+60))}; $requested=@{}
try {
    Write-Output "Diagnostic evidence: $run"
    if($UntilExit) { Write-Output 'GRID2VR_LAUNCH|Installing temporary session files...' }
    if($practiceFlow) { Install-PracticeFlow $game $run $practiceFlow }
    if($devicePreset) { Install-DevicePreset $game $run $devicePreset }
    if($cockpitCamera) { Install-CockpitCamera $game $run $cockpitCamera }
    if($cockpitAssets.Count) { Install-CockpitAssets $game $run $cockpitAssets }
    if($cinemaMatte) { Install-CinemaMatte $game $run $cinemaMatte }
    if($instanceDeployment) { Install-InstanceCapacity $game $run $instanceDeployment }
    foreach ($entry in $entries) {
        # Copy with overwrite disabled, including if another process raced preflight.
        [IO.File]::Copy($entry.source,(Join-Path $game $entry.name),$false)
        if ((Get-FileHash -LiteralPath (Join-Path $game $entry.name)).Hash -ne $entry.sha256) { throw "Deployed file changed before launch: $($entry.name)" }
    }
    if ($selectedSession -and (Get-FileHash -LiteralPath $selectedSession.configuration).Hash -ne $selectedSession.configurationSha256) { throw 'Staged session changed before launch.' }
    if($UntilExit) { Write-Output $(if($launchBackend -eq 'Steam'){'GRID2VR_LAUNCH|Starting GRID 2 through Steam...'}else{'GRID2VR_LAUNCH|Starting GRID 2...'}) }
    Start-Grid2Launch $launchPlan
    $gameWindowReported=$false
    $stereoReadyReported=$false
    $captureCompleteAt=$null
    while ($UntilExit -or $timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        $processes=@(Get-CimInstance Win32_Process -Filter "Name='grid2.exe' OR Name='grid2_avx.exe'")
        foreach ($p in $processes) {
            if (!$seen.ContainsKey([int]$p.ProcessId)) {
                if ($p.ExecutablePath -ne (Join-Path $game $p.Name) -or $p.CreationDate.ToUniversalTime().Ticks -lt ([datetimeoffset]$receipt.startedUtc).UtcTicks) { continue }
                $identity=@{path=$p.ExecutablePath;createdUtc=$p.CreationDate.ToUniversalTime().ToString('o')}
                $seen[[int]$p.ProcessId]=$identity
                $process=Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue
                if ($process) { $null=$process.Handle; $handles[[int]$p.ProcessId]=$process }
                $receipt.processes+=@{id=$p.ProcessId;parent=$p.ParentProcessId;path=$p.ExecutablePath;commandLine=$p.CommandLine;createdUtc=$identity.createdUtc}
                if ($UntilExit -or $RecenterDeviceBase64) { $receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'session.json') }
                if($RuntimeSession -and $UntilExit -and $PlayerControlOnly -and $DesktopBorderless -and $process) {
                    try { Start-DesktopBorderless $root $run $process }
                    catch { Write-Warning "Desktop borderless unavailable; retaining windowed play: $_" }
                }
                if($RuntimeSession -and $UntilExit -and $XrProjection -and !$PlayerControlOnly -and $VrMirrorBorderless -and $process) {
                    try { Start-VrMirrorBorderless $root $run $process }
                    catch { Write-Warning "VR mirror borderless unavailable; retaining windowed play: $_" }
                }
                if($RecenterDeviceBase64 -and $RuntimeSession -and $XrProjection -and $process) {
                    try { Start-RecenterDevice $root $run $RecenterDeviceBase64 $process }
                    catch { [IO.File]::WriteAllText((Join-Path $run 'recenter-controller.json'),(@{result=$_.Exception.Message;requests=0} | ConvertTo-Json)); Write-Warning "Device recenter unavailable: $_" }
                }
                Write-Output "Observed $($p.Name), PID $($p.ProcessId)"
                if($UntilExit) { Write-Output 'GRID2VR_LAUNCH|GRID 2 is running; waiting for its window...' }
            }
        }
        if($UntilExit -and !$gameWindowReported) {
            # Passive observation of retained, owned process handles only. Never
            # activate a window or make the game wait for the progress popup.
            foreach($owned in $handles.Values) {
                try {
                    $owned.Refresh()
                    if(!$owned.HasExited -and $owned.MainWindowHandle -ne [IntPtr]::Zero) {
                        $gameWindowReported=$true
                        if($ProxyMode -eq 'Active') {
                            # Diagnostic only: an inspection failure must not end the session.
                            try {
                                $receipt.rendererLoad=Write-RendererLoad $game $run $owned.Id $entries[0].sha256
                                if(!$receipt.rendererLoad.rendererLoaded) { Write-Warning "GRID 2 did not load GRID2VR's renderer ($($receipt.rendererLoad.reason)); see renderer-load.json." }
                            } catch { Write-Warning "Renderer load check unavailable: $_" }
                        }
                        Write-Output 'GRID2VR_GAME_WINDOW_READY'
                        break
                    }
                } catch { } # An exiting process must not turn progress observation into a session failure.
            }
        }
        if($career.id -ne 'current' -and (Test-Path -LiteralPath (Join-Path $run 'profile-storage.json'))) {
            $careerState=$null
            try { $careerState=Read-ProfileJson (Join-Path $run 'profile-storage.json') } catch { }
            if($careerState.phase -eq 'refused') { $receipt.careerFailure=$careerState.reason; $receipt.result='profile_storage_refused'; break }
        }
        if ($ProxyMode -eq 'Active' -and !$PlayerControlOnly) {
            foreach ($seconds in $captureTimes) {
                if (!$requested.ContainsKey($seconds) -and $timer.Elapsed.TotalSeconds -ge $seconds) {
                    New-Item -ItemType File -Path (Join-Path $run 'capture.request') -Force | Out-Null
                    $requested[$seconds]=$true
                }
            }
        }
        if ($RunKind -eq 'Probe' -and (Test-Path -LiteralPath (Join-Path $run 'probe-complete'))) {
            $receipt.result='probe_window_completed'; break
        }
        if($AutoCaptureFlicker -and $seen.Count -gt 0 -and $processes.Count -gt 0) {
            $decision=Get-FlickerAutomationDecision $run $FlickerCaptureAfterPairs $receipt.automaticFlicker.requested
            if($decision -eq 'capture') {
                # Deployment and process ownership are established above. The
                # render thread consumes this once; there is no input/focus change.
                [IO.File]::WriteAllText((Join-Path $run 'flicker-capture.request'),'Automatic capture after healthy stereo warmup.')
                $receipt.automaticFlicker.requested=$true
                $receipt.automaticFlicker.requestedSeconds=$timer.Elapsed.TotalSeconds
                $receipt.automaticFlicker.outcome='capturing'
                Write-Output "Automatic flicker capture requested: $run"
            } elseif($decision -ne 'wait') {
                if($decision -eq 'complete' -and $FlickerObservationSeconds) {
                    if($null -eq $captureCompleteAt) {
                        $captureCompleteAt=$timer.Elapsed.TotalSeconds
                        Write-Output "Capture complete; continuing bounded observation for $FlickerObservationSeconds seconds without more images."
                    }
                    $receipt.automaticFlicker.observedSeconds=$timer.Elapsed.TotalSeconds-$captureCompleteAt
                    if($receipt.automaticFlicker.observedSeconds -lt $FlickerObservationSeconds) {
                        $receipt.automaticFlicker.outcome='observing'
                        Start-Sleep -Milliseconds 500
                        continue
                    }
                }
                $receipt.automaticFlicker.outcome=$decision
                $receipt.result='probe_window_completed'
                Write-Output "Automatic flicker capture finished: $decision"
                break
            }
        }
        if ($WaitForStereoStart -and !$stereoReadyReported -and (Test-Path -LiteralPath (Join-Path $run 'stereo-ready.txt'))) {
            Write-Output "Stereo waiting: $run; confirm the game is unpaused, then create stereo-start.request here."
            $stereoReadyReported=$true
        }
        if ($seen.Count -gt 0 -and !$processes.Count) { $receipt.result='process_exited'; break }
        if ($UntilExit -and (Test-Path -LiteralPath (Join-Path $run 'session-exit.request'))) { $receipt.result='session_end_requested'; break }
        if (!$seen.Count -and $timer.Elapsed.TotalSeconds -gt $GameStartSeconds) { $receipt.result='no_game_process'; break }
        Start-Sleep -Milliseconds 500
    }
    if ($receipt.result -in @('prepared','probe_window_completed','session_end_requested','profile_storage_refused')) {
        if ($receipt.result -eq 'prepared') { $receipt.result='timeout_owned_game_terminated' }
        if ($RuntimeSession -and $seen.Count -gt 0) {
            # Ask the render thread to finish restoration and release XR first.
            # This is an owned runtime message, not simulated game/window input.
            [IO.File]::WriteAllText((Join-Path $run 'runtime-stop.request'),'Stop rendering; leave the native game running until owned-process recovery.')
            $stopTimer=[Diagnostics.Stopwatch]::StartNew()
            while ($stopTimer.Elapsed.TotalSeconds -lt 5 -and !(Test-Path -LiteralPath (Join-Path $run 'runtime-stopped'))) { Start-Sleep -Milliseconds 100 }
            $receipt.runtimeStopAcknowledged=Test-Path -LiteralPath (Join-Path $run 'runtime-stopped')
        }
        foreach ($id in $seen.Keys) {
            $current=Get-CimInstance Win32_Process -Filter "ProcessId=$id"
            $p=Get-Process -Id $id -ErrorAction SilentlyContinue
            if ($current -and $p -and $current.ExecutablePath -eq $seen[$id].path -and $p.Path -eq $seen[$id].path -and $current.CreationDate.ToUniversalTime().ToString('o') -eq $seen[$id].createdUtc) {
                # The process stays until every thread has ended, and on a busy processor a low-priority
                # one gets no time to do so. An idle thread ignores the class, so raise it as well.
                try {
                    $p.PriorityClass='High'
                    foreach($thread in $p.Threads) { try { if([int]$thread.PriorityLevel -lt 0) { $thread.PriorityLevel='Normal' } } catch {} }
                } catch {}
                Stop-Process -InputObject $p
                if (!$p.WaitForExit(30000)) { throw "Owned diagnostic process $id did not exit." }
                $receipt.terminatedOwnedProcessIds+=@($id)
            }
        }
    }
} catch {
    $receipt.error=$_.Exception.ToString()
    $receipt.errorStack=$_.ScriptStackTrace
    throw
} finally {
    try {
        $receipt.elapsedSeconds=$timer.Elapsed.TotalSeconds
        $receipt.exits=@(foreach($id in $handles.Keys){$process=$handles[$id]; if($process.HasExited){@{id=$id;code=$process.ExitCode}}})
        $faultFile=Join-Path $run 'engine-faults.txt'
        $receipt.engineExceptionObserved=(Test-Path -LiteralPath $faultFile) -and (Get-Item -LiteralPath $faultFile).Length -gt 0
        $receipt.documentResults=@($before | ForEach-Object {$after=if(Test-Path -LiteralPath $_.path){(Get-FileHash -LiteralPath $_.path).Hash}else{$null};@{path=$_.path;before=$_.sha256;after=$after;unchanged=($after -eq $_.sha256)}})
        $documents=Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\GRID 2'
        & (Join-Path $PSScriptRoot 'Write-DiagnosticReceipt.ps1') -Receipt $receipt -Run $run -Documents $documents
    } finally {
        foreach($process in $handles.Values){$process.Dispose()}
        try { Restore-Diagnostic } catch {
            @{error=$_.Exception.ToString();stack=$_.ScriptStackTrace} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'recovery-error.json')
            throw
        }
    }
    if(!$DeferCaptureFinalization) {
        try {
            & (Join-Path $PSScriptRoot 'Finish-Diagnostic.ps1') -RunPath $run -KeepCaptures:$KeepCaptures -PythonPath $PythonPath
        } catch {
            Write-Warning "Capture cleanup deferred: $($_.Exception.Message)"
        }
    }
    Write-Output "Result: $($receipt.result); evidence: $run"
}
