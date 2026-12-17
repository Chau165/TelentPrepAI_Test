[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$localEnvFunctions=Join-Path $PSScriptRoot 'local-env.ps1'
. $localEnvFunctions
$root=Split-Path -Parent $PSScriptRoot
$processRoot=Join-Path $root '.local\runtime'
$state=Join-Path $root '.local\processes'
foreach($name in 'frontend','api','deeptutor','ollama'){
    $pidFile=Join-Path $state "$name.pid"
    if(-not(Test-Path $pidFile)){continue}
    $pidValue=0
    if(-not [int]::TryParse((Get-Content $pidFile -Raw).Trim(),[ref]$pidValue)){Write-Warning "PID file for $name is invalid; left untouched.";continue}
    $process=Get-CimInstance Win32_Process -Filter "ProcessId = $pidValue" -ErrorAction SilentlyContinue
    if(-not $process){Remove-Item $pidFile -Force;Write-Output "$name PID was already stopped.";continue}
    $expected= switch($name){
        'frontend' { $process.Name -eq 'node.exe' -and $process.CommandLine.Contains((Join-Path $root 'frontend\node_modules\vite\bin\vite.js')) }
        'api' { $process.Name -eq 'dotnet.exe' -and $process.CommandLine.Contains((Join-Path $root 'backend\src\TPAI.Api\bin\Debug\net8.0\TPAI.Api.dll')) }
        'deeptutor' { $process.Name -eq 'deeptutor.exe' -and $process.ExecutablePath -and (Test-TpaiPathWithin $process.ExecutablePath $processRoot) }
        'ollama' { $process.Name -eq 'ollama.exe' -and $process.ExecutablePath -and (Test-TpaiPathWithin $process.ExecutablePath $processRoot) }
    }
    if(-not $expected){Write-Warning "$name PID $pidValue không trùng process do workspace quản lý; giữ nguyên.";continue}
    Stop-Process -Id $pidValue -ErrorAction Stop
    Remove-Item $pidFile -Force
    Write-Output "$name stopped (pid $pidValue)."
}
Write-Output 'SQL Server, 9Router và mọi Ollama/DeepTutor không do workspace quản lý được giữ nguyên.'
