[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1')
Import-TpaiLocalEnvironment

$runtimeRoot = $env:TPAI_DEEPTUTOR_RUNTIME_ROOT
if ([string]::IsNullOrWhiteSpace($runtimeRoot) -and $env:DEEPTUTOR_HOME) {
    $runtimeRoot = Split-Path -Parent ([IO.Path]::GetFullPath($env:DEEPTUTOR_HOME))
}
if ([string]::IsNullOrWhiteSpace($runtimeRoot)) {
    throw 'Set TPAI_DEEPTUTOR_RUNTIME_ROOT or DEEPTUTOR_HOME in the environment or .env.local.'
}
$runtimeRoot = [IO.Path]::GetFullPath($runtimeRoot)
$deepTutorHome = if ($env:DEEPTUTOR_HOME) { [IO.Path]::GetFullPath($env:DEEPTUTOR_HOME) } else { Join-Path $runtimeRoot 'home' }
$ollamaModels = if ($env:OLLAMA_MODELS) { [IO.Path]::GetFullPath($env:OLLAMA_MODELS) } else { Join-Path $runtimeRoot 'ollama-models' }
$deepTutorExe = Join-Path $runtimeRoot 'venv\Scripts\deeptutor.exe'
$ollamaExe = Join-Path $runtimeRoot 'ollama\ollama.exe'
$deepTutorBase = if ($env:DeepTutor__BaseUrl) { $env:DeepTutor__BaseUrl.TrimEnd('/') } else { 'http://127.0.0.1:8001' }
$ollamaBase = if ($env:Ollama__BaseUrl) { $env:Ollama__BaseUrl.TrimEnd('/') } else { 'http://127.0.0.1:11434' }
$embeddingModel = if ($env:TPAI_OLLAMA_EMBEDDING_MODEL) { $env:TPAI_OLLAMA_EMBEDDING_MODEL } else { 'nomic-embed-text:tpai-512' }

foreach ($uri in @($deepTutorBase, $ollamaBase)) {
    $parsed = $null
    if (-not [Uri]::TryCreate($uri, [UriKind]::Absolute, [ref]$parsed) -or
        $parsed.Scheme -ne 'http' -or $parsed.Host -notin '127.0.0.1', 'localhost', '::1' -or
        $parsed.Query -or $parsed.Fragment) {
        throw "Local AI endpoint must be an HTTP loopback URL without query or fragment: $uri"
    }
}

function Test-HttpEndpoint([string]$Uri) {
    try {
        $null = Invoke-RestMethod -Uri $Uri -TimeoutSec 3
        return $true
    } catch { return $false }
}

function Wait-HttpEndpoint([string]$Name, [string]$Uri, [int]$TimeoutSeconds = 90) {
    $until = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        if (Test-HttpEndpoint $Uri) { return }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $until)
    throw "$Name did not become healthy at $Uri within $TimeoutSeconds seconds."
}

function Test-Listener([int]$Port) {
    return [bool](Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1)
}

function Start-LocalService([string]$Name, [string]$Executable, [string[]]$Arguments, [string]$HealthUri) {
    if (Test-HttpEndpoint $HealthUri) {
        Write-Output "$Name is already healthy."
        return
    }
    if (-not (Test-Path -LiteralPath $Executable)) { throw "$Name executable is missing: $Executable" }
    $uri = [Uri]$HealthUri
    if (Test-Listener $uri.Port) {
        Write-Output "$Name already has a listener. Waiting for its health check..."
        Wait-HttpEndpoint $Name $HealthUri
        return
    }
    $logRoot = Join-Path $runtimeRoot 'logs'
    New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
    $stdout = Join-Path $logRoot "$Name-serve.log"
    $stderr = Join-Path $logRoot "$Name-serve.err.log"
    $null = Start-Process -FilePath $Executable -ArgumentList $Arguments -WorkingDirectory $runtimeRoot `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WindowStyle Hidden -PassThru
    Write-Output "Starting $Name..."
    Wait-HttpEndpoint $Name $HealthUri
}

if (-not (Test-Path -LiteralPath $deepTutorHome)) { throw "DeepTutor home is missing: $deepTutorHome" }
if (-not (Test-Path -LiteralPath $ollamaModels)) { throw "Ollama model directory is missing: $ollamaModels" }

$env:DEEPTUTOR_HOME = $deepTutorHome
$env:OLLAMA_MODELS = $ollamaModels
$env:OLLAMA_HOST = '127.0.0.1:11434'
$env:OLLAMA_CONTEXT_LENGTH = '512'
$env:OLLAMA_NUM_PARALLEL = '1'
$env:OLLAMA_MAX_LOADED_MODELS = '1'
$env:OLLAMA_KEEP_ALIVE = '1m'

Start-LocalService 'ollama' $ollamaExe @('serve') "$ollamaBase/api/tags"
$models = Invoke-RestMethod -Uri "$ollamaBase/api/tags" -TimeoutSec 5
if (-not ($models.models | Where-Object { $_.name -eq $embeddingModel })) {
    throw "Ollama model '$embeddingModel' is missing. The embedding model must be installed before running the API."
}
$body = @{ model = $embeddingModel; input = 'TalentPrepAI startup check' } | ConvertTo-Json -Compress
$embedding = Invoke-RestMethod -Uri "$ollamaBase/api/embed" -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 90
if (@($embedding.embeddings).Count -lt 1 -or @($embedding.embeddings[0]).Count -ne 768) {
    throw "Ollama embedding smoke check failed for '$embeddingModel'."
}
Write-Output "Ollama embedding is ready ($embeddingModel, 768 dimensions)."

Start-LocalService 'deeptutor' $deepTutorExe @('serve', '--host', '127.0.0.1', '--port', '8001') "$deepTutorBase/health/ready"
Wait-HttpEndpoint 'DeepTutor Knowledge' "$deepTutorBase/api/knowledge-bases/health" 30
Wait-HttpEndpoint 'DeepTutor Books' "$deepTutorBase/api/books/health" 30
Write-Output 'Local AI services are ready.'
