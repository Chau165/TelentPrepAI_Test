[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$DotnetRunArguments
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$apiProject = Join-Path $root 'backend\src\TPAI.Api\TPAI.Api.csproj'

& (Join-Path $PSScriptRoot 'ensure-local-ai-services.ps1')

& dotnet run --project $apiProject @DotnetRunArguments
exit $LASTEXITCODE
