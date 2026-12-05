[CmdletBinding()]
param([Parameter(Mandatory)][string]$Pack,[switch]$Check)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Paths.ps1')
$python=Get-Grid2Python $root
$arguments=@((Join-Path $PSScriptRoot 'publish_track.py'),'--pack',$Pack)
if($Check) { $arguments+='--check' }
& $python @arguments
if($LASTEXITCODE) { throw 'Track pack publication stopped. Existing release assets were retained; inspect the error before retrying.' }
