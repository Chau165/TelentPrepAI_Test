[CmdletBinding()]
param()

$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$startScript=Join-Path $root 'scripts\start-local.ps1'
if(-not(Test-Path $startScript)){throw 'scripts/start-local.ps1 is missing.'}
& $startScript -SkipApi -SkipFrontend
