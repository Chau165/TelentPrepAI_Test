[CmdletBinding()]
param([switch]$Json)
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'local-env.ps1')
$root = Get-TpaiLocalRoot
$envFile = Join-Path $root '.env.local'
if (Test-Path -LiteralPath $envFile) {
    $presentKeys=@{}
    $configuredValues=@{}
    foreach($line in Get-Content -LiteralPath $envFile){if($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$'){$presentKeys[$Matches[1]]=$true;$configuredValues[$Matches[1]]=$Matches[2].Trim().Trim('"').Trim("'")}}
    Import-TpaiLocalEnvironment
}else{$presentKeys=@{};$configuredValues=@{}}
$python = $null
if (Get-Command py -ErrorAction SilentlyContinue) { $python='py -3.11';$pyOutput=py -3.11 -c 'import sys; print(sys.version_info[:2])' 2>$null }
elseif (Get-Command python -ErrorAction SilentlyContinue) { $python='python';$pyOutput=python -c 'import sys; print(sys.version_info[:2])' 2>$null }
if(-not $pyOutput){$pyOutput=''}
$checks = [System.Collections.Generic.List[object]]::new()
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail) { $checks.Add([pscustomobject]@{Name=$Name;Status=if($Ok){'PASS'}else{'BLOCKED'};Detail=$Detail}) }
function Test-Url([string]$Uri, [string]$Name) {
    try {
        $status = Get-TpaiHttpStatus -Uri $Uri -TimeoutMilliseconds 4000
        Add-Check $Name ($status -ge 200 -and $status -lt 300) "HTTP $status"
    } catch { Add-Check $Name $false 'Không truy cập được; xác minh dịch vụ/cổng.' }
}

$root = Get-TpaiLocalRoot
$git = Get-Command git -ErrorAction SilentlyContinue
Add-Check 'Git' ([bool]$git) $(if($git){(git --version)}else{'Chưa cài Git.'})
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$sdk = if($dotnet){dotnet --list-sdks | Select-String '^8\.' | Select-Object -First 1}
Add-Check '.NET 8 SDK' ([bool]$sdk) $(if($sdk){$sdk.ToString().Trim()}else{'Cần .NET 8 SDK.'})
$node = Get-Command node -ErrorAction SilentlyContinue
$nodeVersion = if($node){node --version}else{$null}
Add-Check 'Node.js' ([bool]$node -and [version]($nodeVersion.TrimStart('v')) -ge [version]'18.0') $(if($nodeVersion){$nodeVersion}else{'Cần Node.js >=18.'})
Add-Check 'npm' ([bool](Get-Command npm -ErrorAction SilentlyContinue)) $(if(Get-Command npm -ErrorAction SilentlyContinue){(npm --version)}else{'npm chưa cài.'})
Add-Check 'Python 3.11 runtime' ([bool]$python -and $pyOutput -match '\(3, 11\)') $(if($python){$pyOutput}else{'Python 3.11 launcher/runtime is missing.'})
$driveName = [IO.Path]::GetPathRoot($root).TrimEnd('\').TrimEnd(':')
$drive = Get-PSDrive -Name $driveName -ErrorAction SilentlyContinue
Add-Check 'Workspace disk space' ([bool]$drive -and $drive.Free -gt 2GB) $(if($drive){"$([math]::Round($drive.Free/1GB,1)) GiB free; 2 GiB minimum, model needs additional space."}else{'Workspace drive could not be identified.'})
$vendor = (Test-Path (Join-Path $root 'vendor\deeptutor\pyproject.toml')) -and (Test-Path (Join-Path $root 'vendor\deeptutor\LICENSE')) -and (Test-Path (Join-Path $root 'vendor\deeptutor\THIRD_PARTY_NOTICES.md')) -and (Test-Path (Join-Path $root 'vendor\deeptutor\UPSTREAM_PROVENANCE.txt'))
Add-Check 'DeepTutor source' $vendor $(if($vendor){'Vendored source and LICENSE found.'}else{'Vendored source is missing.'})
$hasEnvFile = Test-Path -LiteralPath $envFile
Add-Check 'Private configuration' $hasEnvFile $(if($hasEnvFile){'.env.local exists; values are hidden.'}else{'.env.local is missing.'})
if($presentKeys.ContainsKey('ConnectionStrings__DefaultConnection') -or $env:ConnectionStrings__DefaultConnection){
    $configuredConnection=$env:ConnectionStrings__DefaultConnection
    if(-not $configuredConnection -and $configuredValues.ContainsKey('ConnectionStrings__DefaultConnection')){$configuredConnection=$configuredValues['ConnectionStrings__DefaultConnection']}
    $safe=Test-TpaiLocalDatabaseConnection $configuredConnection
    Add-Check 'SQL Server target safety' $safe 'Connection value hidden; target must be local and catalog must be an approved disposable suffix or TalentPrepAI_Review_3NF.'
    if($safe){Add-Check 'SQL Server baseline provisioning' $false 'A safe local target is configured, but approved baseline DDL and manager provisioning are not included.'}
}else{Add-Check 'SQL Server target safety' $false 'Set a private, independent local/test SQL Server connection string in .env.local or the process environment.'}
if($env:ASPNETCORE_URLS -and (Test-TpaiCredentialFreeHttpUri $env:ASPNETCORE_URLS.Split(',')[0])){$apiHealth="$($env:ASPNETCORE_URLS.Split(',')[0].TrimEnd('/'))/health";Test-Url $apiHealth 'TalentPrep API';Test-Url ($apiHealth -replace '/health$','/ready') 'API database readiness'}else{Add-Check 'TalentPrep API URL' $false 'Configure ASPNETCORE_URLS with a credential-free HTTP(S) endpoint.'}
if($env:DeepTutor__BaseUrl -and (Test-TpaiCredentialFreeHttpUri $env:DeepTutor__BaseUrl)){$deepTutorUri=[uri]$env:DeepTutor__BaseUrl;if($deepTutorUri.Host -notin '127.0.0.1','localhost','::1' -and $deepTutorUri.Scheme -ne 'https'){Add-Check 'DeepTutor URL security' $false 'Remote DeepTutor requires HTTPS.'}else{$deepTutorBase=$env:DeepTutor__BaseUrl.TrimEnd('/');foreach($item in @(@{Name='DeepTutor';Path='/health/ready'},@{Name='DeepTutor Knowledge';Path='/api/knowledge-bases/health'},@{Name='DeepTutor Books';Path='/api/books/health'})){Test-Url "$deepTutorBase$($item.Path)" $item.Name}}}elseif($env:DeepTutor__BaseUrl){Add-Check 'DeepTutor URL security' $false 'Configure a credential-free HTTP(S) URL without query tokens or fragments.'}else{Add-Check 'DeepTutor URL' $false 'Configure DeepTutor__BaseUrl with a credential-free endpoint for health checks.'}
$comboEndpoint=if($env:NineRouter__BaseUrl){$env:NineRouter__BaseUrl}else{''}
$hasRouterKey=[bool]$env:NINEROUTER_API_KEY
Add-Check '9Router endpoint config' ([bool]$comboEndpoint -and [bool](Test-TpaiCredentialFreeHttpUri $comboEndpoint)) $(if($comboEndpoint -and (Test-TpaiCredentialFreeHttpUri $comboEndpoint)){'Credential-free endpoint configured; URL is hidden.'}elseif($comboEndpoint){'Configure a valid credential-free HTTP(S) endpoint without query tokens or fragments.'}else{'Set a private NineRouter__BaseUrl; no endpoint is assumed.'})
Add-Check '9Router credential' $hasRouterKey $(if($hasRouterKey){'Credential present; value is hidden.'}else{'NINEROUTER_API_KEY is missing from process/.env.local.'})
if($hasRouterKey -and $env:NineRouter__ComboModel -and (Test-TpaiCredentialFreeHttpUri $comboEndpoint)){try{$routerUri=[uri]$comboEndpoint;if($routerUri.Host -notin '127.0.0.1','localhost','::1' -and $routerUri.Scheme -ne 'https'){throw 'Remote gateway must use HTTPS.'};$models=Invoke-RestMethod -Uri "$($comboEndpoint.TrimEnd('/'))/models" -Headers @{Authorization="Bearer $env:NINEROUTER_API_KEY"} -TimeoutSec 8;$ids=@($models.data|ForEach-Object id);Add-Check '9Router model discovery' ($ids -contains $env:NineRouter__ComboModel) $(if($ids -contains $env:NineRouter__ComboModel){'Configured alias advertised by gateway.'}else{'Alias not advertised; model is not changed.'})}catch{Add-Check '9Router model discovery' $false 'Gateway authentication/connectivity failed; response body is not logged.'}}elseif($hasRouterKey -and $env:NineRouter__BaseUrl){Add-Check '9Router model discovery security' $false 'Model discovery blocked: configure a valid credential-free HTTPS endpoint (HTTP allowed only on loopback).'}elseif(($hasRouterKey -or $env:NineRouter__ComboModel) -and -not (Test-TpaiCredentialFreeHttpUri $comboEndpoint)){Add-Check '9Router model discovery security' $false 'Model discovery blocked: configure a valid credential-free endpoint.'}else{Add-Check '9Router model discovery' $false 'Set a private model alias, credential, and credential-free endpoint to enable discovery.'}
$env:OLLAMA_MODELS=if($env:OLLAMA_MODELS){$env:OLLAMA_MODELS}else{Join-Path $root '.local\runtime\ollama\models'}
$externalOllamaModels=$env:OLLAMA_MODELS -and -not (Test-TpaiPathWithin $env:OLLAMA_MODELS (Join-Path $root '.local'))
$ollamaPath=Join-Path $root '.local\runtime\ollama\ollama.exe'
$ollamaExe=if(Get-Command ollama -ErrorAction SilentlyContinue){(Get-Command ollama).Source}elseif(Test-Path $ollamaPath){$ollamaPath}else{$null}
$ollamaBaseUrl=if($env:Ollama__BaseUrl){$env:Ollama__BaseUrl}else{''}
$ollamaAvailable=$false
$ollamaConfigured=$false
$ollamaUri=$null
$ollamaConfigured=$ollamaBaseUrl -and (Test-TpaiCredentialFreeHttpUri $ollamaBaseUrl)
if($ollamaConfigured){$ollamaUri=[uri]$ollamaBaseUrl;if($ollamaUri.Host -notin '127.0.0.1','localhost','::1' -and $ollamaUri.Scheme -ne 'https'){$ollamaConfigured=$false};if($ollamaConfigured){$ollamaOrigin=$ollamaUri.GetLeftPart([System.UriPartial]::Authority);try{$ollamaTags=Invoke-RestMethod -Uri "$ollamaOrigin/api/tags" -TimeoutSec 5;$ollamaAvailable=$true}catch{$ollamaAvailable=$false}}}
if($ollamaAvailable){
    $names=if($ollamaAvailable){@($ollamaTags.models|ForEach-Object name)}else{@()}
    $model=$names|Where-Object {$_ -match '^nomic-embed-text(:|$)'}|Select-Object -First 1
    Add-Check 'Ollama embedding model' ([bool]$model) $(if($model){"Model hiện diện: $model; kiểm tra dimension bằng smoke embedding bên dưới."}else{'Thiếu nomic-embed-text; model không tự tải.'})
    if($model){try{$vector=Invoke-RestMethod -Uri $ollamaBaseUrl -Method Post -ContentType 'application/json' -Body (@{model=$model;input='TalentPrep local embedding health check'}|ConvertTo-Json -Compress) -TimeoutSec 20;$dimension=@($vector.embeddings[0]).Count;Add-Check 'Ollama vector dimension' ($dimension -eq 768) "Dimension=$dimension; expected 768."}catch{Add-Check 'Ollama vector dimension' $false 'Embedding smoke failed; model/error body is not logged.'}}
}elseif(-not $ollamaConfigured){Add-Check 'Ollama URL security' $false 'Configure a valid credential-free HTTP(S) endpoint; remote services require HTTPS.'}else{Add-Check 'Ollama service' $false 'Verify the configured embedding service is reachable.'}
$runtimeVenv=Test-Path (Join-Path $root '.local\runtime\deeptutor\venv\Scripts\deeptutor.exe')
if($runtimeVenv){Add-Check 'DeepTutor venv' $true 'Venv riêng trong .local/runtime.'}elseif($env:DEEPTUTOR_HOME -and (Test-Path (Join-Path (Split-Path $env:DEEPTUTOR_HOME -Parent) 'venv\Scripts\deeptutor.exe'))){Add-Check 'DeepTutor venv' $true 'Existing external virtual environment detected; no files moved.'}else{Add-Check 'DeepTutor venv' $false 'Run scripts/bootstrap-local.ps1 to create a fresh isolated venv.'}
if($env:DEEPTUTOR_HOME -and (Test-Path (Join-Path $env:DEEPTUTOR_HOME 'data\knowledge_bases'))){$kbCount=(Get-ChildItem (Join-Path $env:DEEPTUTOR_HOME 'data\knowledge_bases') -Directory -ErrorAction SilentlyContinue).Count;Add-Check 'DeepTutor KB data' ($kbCount -gt 0) "Found $kbCount KB folders at configured home; contents stay local."}else{$dtHome=Join-Path $root '.local\runtime\deeptutor\home';if(Test-Path (Join-Path $dtHome 'data\knowledge_bases')){$kbCount=(Get-ChildItem (Join-Path $dtHome 'data\knowledge_bases') -Directory -ErrorAction SilentlyContinue).Count;Add-Check 'DeepTutor KB data' ($kbCount -gt 0) "Found $kbCount KB folders at local runtime home."}else{Add-Check 'DeepTutor KB data' $false 'DEEPTUTOR_HOME chưa cấu hình hoặc không có Knowledge Base; không tạo mẫu.'}}
foreach($entry in @(@{Name='API';Url=$env:ASPNETCORE_URLS},@{Name='Vite';Url='http://127.0.0.1:5173'},@{Name='DeepTutor';Url=$env:DeepTutor__BaseUrl},@{Name='Ollama';Url=$ollamaBaseUrl},@{Name='9Router';Url=$comboEndpoint})){if($entry.Url -and (Test-TpaiCredentialFreeHttpUri $entry.Url)){$uri=[uri]$entry.Url.Split(',')[0];if($uri.Host -in '127.0.0.1','localhost','::1' -and $uri.Port -gt 0){$listener=Get-NetTCPConnection -State Listen -LocalPort $uri.Port -ErrorAction SilentlyContinue|Select-Object -First 1;Add-Check "$($entry.Name) port" ([bool]$listener) $(if($listener){"Listening (pid $($listener.OwningProcess))."}else{'Not listening.'})}}}
if($Json){$checks | ConvertTo-Json -Depth 3}else{$checks | Format-Table -AutoSize}
if(($checks | Where-Object Status -eq 'BLOCKED').Count){exit 1}
