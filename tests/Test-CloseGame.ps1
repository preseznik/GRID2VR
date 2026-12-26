# Ending a session must close GRID 2 even while another program keeps the processor busy. Runs the
# closing lines of Run-Diagnostic.ps1 on a program whose low-priority threads get no processor time.
param([Parameter(Mandatory)][string]$Program)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'tools/Run-Diagnostic.ps1'),[ref]$null,[ref]$null)
$stop=@($ast.FindAll({param($node) $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -eq 'Stop-Process'},$true))
if($stop.Count -ne 1) { throw 'Run-Diagnostic.ps1 no longer has exactly one place that closes the game.' }
$block=$stop[0]; while($block -isnot [Management.Automation.Language.StatementBlockAst]) { $block=$block.Parent }
$lines=@($block.Statements | ForEach-Object { $_.Extent.Text })
$last=0..($lines.Count-1) | Where-Object { $lines[$_] -like 'Stop-Process*' }
if($lines[$last+1] -notlike '*WaitForExit(30000)*') { throw 'Closing the game no longer waits for it.' }
$close=[scriptblock]::Create($lines[0..$last] -join "`n")
$busy=$null; $p=$null
try {
    $busy=Start-Process -FilePath $Program -ArgumentList 'busy','20000' -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 300
    $p=Start-Process -FilePath $Program -ArgumentList 'starved','30000' -PassThru -WindowStyle Hidden
    for($i=0;$i -lt 40 -and @($p.Threads | Where-Object { [int]$_.PriorityLevel -lt 0 }).Count -lt 3;$i++) { Start-Sleep -Milliseconds 50; $p.Refresh() }
    if(@($p.Threads | Where-Object { [int]$_.PriorityLevel -eq -15 }).Count -ne 1) { throw 'The program has no idle thread to test with.' }
    $clock=[Diagnostics.Stopwatch]::StartNew()
    . $close
    # Only the handle counts: the exit code is set long before the process has ended.
    if(!$p.WaitForExit(3000)) { throw 'The program was still there 3 s after closing it.' }
    if($busy.HasExited) { throw 'The processor was no longer busy.' }
    "Closed on a busy processor after $($clock.ElapsedMilliseconds) ms."
} finally {
    foreach($x in $busy,$p) { if($x) { if(!$x.HasExited) { $x.Kill() }; $x.Dispose() } }
}
