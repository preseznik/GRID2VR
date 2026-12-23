$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
# Evaluate only each real parameter block: never execute the deployment/launch body.
foreach($name in @('Start-UserSession.ps1','Run-StereoProbe.ps1','Run-Diagnostic.ps1')) {
    $tokens=$null; $errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root "tools/$name"),[ref]$tokens,[ref]$errors)
    if($errors.Count) { throw "$name has parser errors: $errors" }
    $bind=[scriptblock]::Create($ast.ParamBlock.Extent.Text+"`n@{distance=`$HudDistance;follow=`$HudFollowView;hidden=`$HudHiddenElements;performance=[bool]`$PerformanceDisplay;performanceFollow=`$PerformanceFollowView;placement=`$HudPlacement;wheel=`$WheelRotation}")
    $extra=if($name -eq 'Run-StereoProbe.ps1'){@{HardwareSettingsFile='unused-fixture.xml'}}else{@{}}
    $defaults=& $bind @extra
    if($defaults.performanceFollow -ne 1) { throw "$name changed performance placement for existing users." }
    foreach($follow in @(0,1)) {
        $bound=& $bind @extra -PerformanceDisplay -PerformanceFollowView $follow
        if($bound.performanceFollow -ne $follow) { throw "$name lost performance placement." }
    }
    if($defaults.distance -ne 1 -or $defaults.follow -ne 0 -or $defaults.hidden -ne 1 -or $defaults.performance) { throw "$name changed the HUD/performance defaults." }
    if($defaults.placement -cne '') { throw "$name changed the HUD placement default." }
    foreach($placement in @('','100,0,0','85,-6,4','200,30,-30')) { if((& $bind @extra -HudPlacement $placement).placement -cne $placement) { throw "$name lost the HUD placement." } }
    if($defaults.wheel -ne 0) { throw "$name changed the cockpit wheel by default." }
    foreach($wheel in @(0,180,900,2520)) { if((& $bind @extra -WheelRotation $wheel).wheel -ne $wheel) { throw "$name lost the wheel rotation." } }
    foreach($distance in @(1,1.5,7.5,20)) {
        $bound=& $bind @extra -HudDistance $distance -HudFollowView 1 -HudHiddenElements 31 -PerformanceDisplay
        if($bound.distance -ne $distance -or $bound.follow -ne 1 -or $bound.hidden -ne 31 -or !$bound.performance) { throw "$name lost a HUD/performance option." }
    }
    foreach($invalid in @(@{PerformanceFollowView=2},@{PerformanceFollowView=-1},@{HudDistance=0.5},@{HudDistance=20.5},@{HudDistance=1.25},@{HudFollowView=2},@{HudHiddenElements=-1},@{HudHiddenElements=32},@{HudPlacement='100'},@{HudPlacement='100,0'},@{HudPlacement='1.5,0,0'},@{HudPlacement='100,0,0;x'},@{WheelRotation=90},@{WheelRotation=2521},@{WheelRotation=-900})) {
        $rejected=$false
        try { $null=& $bind @extra @invalid } catch [Management.Automation.ParameterBindingException] { $rejected=$true }
        if(!$rejected) { throw "$name accepted invalid HUD parameters: $($invalid | ConvertTo-Json -Compress)" }
    }
}
# Exercise the actual request-writing statement, with no game/install access.
$fixture=Join-Path $root ('build/vr-hud-options-test-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture) | Out-Null
$oldCulture=[Globalization.CultureInfo]::CurrentCulture
try {
    $tokens=$null; $errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'tools/Run-Diagnostic.ps1'),[ref]$tokens,[ref]$errors)
    $statement=$ast.Find({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.Contains("'vr-hud.request'")},$false)
    if(!$statement) { throw 'Missing native HUD request writer.' }
    $write=[scriptblock]::Create($statement.Extent.Text)
    $run=$fixture; $RuntimeSession=$true; $ReplayStereo=$true; $PlayerControlOnly=$false
    $HudDistance=[decimal]7.5; $HudFollowView=1; $HudHiddenElements=31
    [Globalization.CultureInfo]::CurrentCulture=[Globalization.CultureInfo]::GetCultureInfo('sl-SI')
    & $write
    $request=Join-Path $fixture 'vr-hud.request'
    if([IO.File]::ReadAllText($request) -cne '7.5 1 31') { throw 'HUD request is not invariant ASCII or lost its settings.' }
    # Size, height and sideways follow only when they differ from the defaults, for a renderer that reads them.
    $proxy=Join-Path $fixture 'renderer.bin';[IO.File]::WriteAllText($proxy,'old')
    $HudPlacement='100,0,0'; & $write
    if([IO.File]::ReadAllText($request) -cne '7.5 1 31') { throw 'The default HUD placement changed the request.' }
    $HudPlacement='85,-6,4';$refused=$false; try { & $write } catch { $refused=$true }
    if(!$refused) { throw 'An older renderer accepted a HUD placement.' }
    [IO.File]::WriteAllText($proxy,'x grid2vr-hud-commit-v1 y'); & $write
    if([IO.File]::ReadAllText($request) -cne '7.5 1 31 85 -6 4') { throw 'The HUD placement was not written.' }
    foreach($HudPlacement in @('45,0,0','205,0,0','101,0,0','100,31,0','100,0,-31')) { $refused=$false; try { & $write } catch { $refused=$true }; if(!$refused) { throw "Accepted HUD placement $HudPlacement" } }
    $HudPlacement=''
    [IO.File]::Delete($request)
    $PlayerControlOnly=$true
    & $write
    if([IO.File]::Exists($request)) { throw 'Desktop-only session acquired a VR HUD request.' }
    # The cockpit wheel works on Desktop too, but never online or with a renderer that cannot do it.
    $statement=$ast.Find({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.Contains("'wheel-rotation.request'")},$false)
    if(!$statement) { throw 'Missing cockpit wheel request writer.' }
    $writeWheel=[scriptblock]::Create($statement.Extent.Text)
    $request=Join-Path $fixture 'wheel-rotation.request'; $OnlineLaunch=$false; $WheelRotation=0; & $writeWheel
    if([IO.File]::Exists($request)) { throw 'The cockpit wheel changed without being asked.' }
    $WheelRotation=900; $refused=$false; try { & $writeWheel } catch { $refused=$true }
    if(!$refused -or [IO.File]::Exists($request)) { throw 'An older renderer accepted the cockpit wheel.' }
    [IO.File]::WriteAllText($proxy,'x grid2vr-wheel-rotation-v1 y'); $OnlineLaunch=$true; & $writeWheel
    if([IO.File]::Exists($request)) { throw 'An online session acquired the cockpit wheel.' }
    $OnlineLaunch=$false; & $writeWheel
    if([IO.File]::ReadAllText($request) -cne "grid2vr-wheel-rotation-v1 900`n") { throw 'The cockpit wheel request is wrong.' }
    # Desktop sessions hand over their own, shorter list of settings; both lists must carry the wheel.
    $probe=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'tools/Run-StereoProbe.ps1'),[ref]$null,[ref]$null)
    $desktop=$probe.Find({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.StartsWith('if($PlayerControlOnly) {') -and $node.Extent.Text.Contains('PlayerControlOnly=$true')},$true)
    $all=@($desktop.Parent.Statements); $from=$all.IndexOf($desktop); $to=$from; while($all[$to].Extent.Text -notlike '*Run-Diagnostic.ps1*') { $to++ }
    $handOver=[scriptblock]::Create("param(`$PlayerControlOnly,`$WheelRotation)`n`$career=@{id=''}; `$parameters=@{}`n"+(($all[$from..($to-1)] | ForEach-Object { $_.Extent.Text }) -join "`n")+"`n`$parameters")
    foreach($only in @($true,$false)) { if((& $handOver $only 540).WheelRotation -ne 540) { throw 'A launch lost the wheel rotation on its way to the session.' } }
    $statement=$ast.Find({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.StartsWith('if ($PerformanceDisplay)')},$false)
    if(!$statement) { throw 'Missing performance request writer.' }
    $write=[scriptblock]::Create($statement.Extent.Text)
    foreach($enabled in @($false,$true)) {
        foreach($follow in @(0,1)) {
            $PerformanceDisplay=$enabled; $PerformanceFollowView=$follow
            & $write
            $request=Join-Path $fixture 'performance-display.request'
            $fixed=Join-Path $fixture 'performance-display-fixed.request'
            if([IO.File]::Exists($request) -ne $enabled -or [IO.File]::Exists($fixed) -ne ($enabled -and !$follow)) { throw 'Incorrect performance placement request.' }
            [IO.File]::Delete($request); [IO.File]::Delete($fixed)
        }
    }
} finally {
    [Globalization.CultureInfo]::CurrentCulture=$oldCulture
    if([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($fixture)) -ne (Join-Path $root 'build')) { throw 'Fixture escaped build.' }
    foreach($file in [IO.Directory]::EnumerateFiles($fixture)) { [IO.File]::Delete($file) }
    [IO.Directory]::Delete($fixture)
}
'VR HUD and cockpit wheel parameter validation, preserved defaults, invariant request and desktop isolation passed.'
