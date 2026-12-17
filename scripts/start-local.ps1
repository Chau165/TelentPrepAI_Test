[CmdletBinding()]
param([switch]$SkipDeepTutor,[switch]$SkipApi,[switch]$SkipFrontend)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1')
Import-TpaiLocalEnvironment
$root=Get-TpaiLocalRoot
$env:ConnectionStrings__DefaultConnection=if($env:ConnectionStrings__DefaultConnection){$env:ConnectionStrings__DefaultConnection}else{$null}
$externalHome=$false
$externalOllamaModels=$false
$runtime=Join-Path $root '.local\runtime'
$externalHome=$env:DEEPTUTOR_HOME -and -not (Test-TpaiPathWithin $env:DEEPTUTOR_HOME (Join-Path $root '.local'))
$externalOllamaModels=$env:OLLAMA_MODELS -and -not (Test-TpaiPathWithin $env:OLLAMA_MODELS (Join-Path $root '.local'))
$env:DEEPTUTOR_HOME=if($env:DEEPTUTOR_HOME){$env:DEEPTUTOR_HOME}else{Join-Path $runtime 'deeptutor\home'}
$env:OLLAMA_MODELS=if($env:OLLAMA_MODELS){$env:OLLAMA_MODELS}else{Join-Path $runtime 'ollama\models'}
$env:Ollama__BaseUrl=if($env:Ollama__BaseUrl){$env:Ollama__BaseUrl}else{''}
$env:DEEPTUTOR_SETUP_LLM_KEY=if($env:NINEROUTER_API_KEY){$env:NINEROUTER_API_KEY}else{$null}
$env:AcademicStaging__RootPath=if($env:AcademicStaging__RootPath){$env:AcademicStaging__RootPath}else{Join-Path $root '.local\data\staging'}
$env:DeepTutor__BaseUrl=if($env:DeepTutor__BaseUrl){$env:DeepTutor__BaseUrl}else{''}
$env:NineRouter__BaseUrl=if($env:NineRouter__BaseUrl){$env:NineRouter__BaseUrl}else{''}
$env:DeepTutor__UsernameEnv='DEEPTUTOR_SERVICE_USERNAME'
$env:DeepTutor__PasswordEnv='DEEPTUTOR_SERVICE_PASSWORD'
$env:ASPNETCORE_URLS=if($env:ASPNETCORE_URLS){$env:ASPNETCORE_URLS}else{'http://127.0.0.1:8080'}
$env:Database__Required=if($env:Database__Required){$env:Database__Required}else{'true'}
$env:Database__ApplyMigrations=if($env:Database__ApplyMigrations){$env:Database__ApplyMigrations}else{'false'}
foreach($d in @((Join-Path $root '.local\logs'),(Join-Path $root '.local\processes'))){New-Item -ItemType Directory -Path $d -Force|Out-Null}
$ollama=Get-Command ollama -ErrorAction SilentlyContinue
$ollamaExe=if($ollama){$ollama.Source}else{Join-Path $runtime 'ollama\ollama.exe'}
$deeptutor=Join-Path $runtime 'deeptutor\venv\Scripts\deeptutor.exe'
if(-not $SkipDeepTutor){
    if(-not $env:Ollama__BaseUrl){Write-Warning 'Ollama__BaseUrl is not configured; embedding service checks/start are skipped.'}
    $ollamaUri=$null
    if($env:Ollama__BaseUrl -and -not (Test-TpaiCredentialFreeHttpUri $env:Ollama__BaseUrl)){throw 'Ollama__BaseUrl must be a valid credential-free HTTP(S) endpoint.'}
    if($env:Ollama__BaseUrl){$ollamaUri=[uri]$env:Ollama__BaseUrl}
    if($ollamaUri -and $ollamaUri.Host -notin '127.0.0.1','localhost','::1' -and $ollamaUri.Scheme -ne 'https'){throw 'Remote embedding endpoints must use HTTPS.'}
    $ollamaOrigin=if($ollamaUri){$ollamaUri.GetLeftPart([System.UriPartial]::Authority)}else{''}
    $ollamaHealthUrl=if($ollamaUri){"$ollamaOrigin/api/tags"}else{''}
    $ollamaStatus=if($ollamaHealthUrl){Get-TpaiHttpStatus -Uri $ollamaHealthUrl -TimeoutMilliseconds 1500}else{0}
    if($ollamaStatus -ge 200 -and $ollamaStatus -lt 300){
        Write-Output 'Ollama already healthy; preserving the existing service and model store.'
        }elseif($ollamaUri -and (Test-Path $ollamaExe)){
        $ollamaManaged=Test-Path (Join-Path $root '.local\processes\ollama.pid')
        if($ollamaUri.Scheme -ne 'http' -or $ollamaUri.Host -ne '127.0.0.1'){throw 'Ollama binary startup only supports an HTTP 127.0.0.1 endpoint; start another configured service separately.'}
        $listener=Get-TpaiListeningProcess $ollamaUri.Port
        if($listener){throw "Ollama port $($ollamaUri.Port) already has an unhealthy process; leaving it untouched."}
        $env:OLLAMA_HOST="127.0.0.1:$($ollamaUri.Port)"
        if($externalOllamaModels -and -not $ollamaManaged){throw 'OLLAMA_MODELS external store is configured but Ollama is not ready; refusing to start a local instance.'}
        Start-TpaiManagedProcess 'ollama' $ollamaExe @('serve') $root
        Wait-TpaiHttp 'Ollama' $ollamaHealthUrl 45|Out-Null
    }else{Write-Warning 'Ollama embedding service is not configured or available.'}
    if(-not $env:DeepTutor__BaseUrl){Write-Warning 'DeepTutor__BaseUrl is not configured; DeepTutor checks/start are skipped.'}
    $deepTutorUri=$null
    if($env:DeepTutor__BaseUrl -and -not (Test-TpaiCredentialFreeHttpUri $env:DeepTutor__BaseUrl)){throw 'DeepTutor__BaseUrl must be a valid credential-free HTTP(S) endpoint.'}
    if($env:DeepTutor__BaseUrl){$deepTutorUri=[uri]$env:DeepTutor__BaseUrl}
    if($deepTutorUri -and $deepTutorUri.Host -notin '127.0.0.1','localhost','::1' -and $deepTutorUri.Scheme -ne 'https'){throw 'Remote DeepTutor endpoints must use HTTPS.'}
    $deepTutorBase=if($deepTutorUri){$env:DeepTutor__BaseUrl.TrimEnd('/')}else{''}
    $dtStatus=if($deepTutorBase){Get-TpaiHttpStatus -Uri "$deepTutorBase/health/ready" -TimeoutMilliseconds 1500}else{0}
    if($dtStatus -ge 200 -and $dtStatus -lt 300){
        Write-Output 'DeepTutor already healthy; preserving the existing service and Knowledge Bases.'
    }elseif($externalHome){
        Write-Warning 'DEEPTUTOR_HOME is outside the checkout; auto-start is skipped to preserve external data.'
    }elseif($deepTutorUri -and (Test-Path $deeptutor)){
        if($deepTutorUri.Host -notin '127.0.0.1','localhost','::1'){throw 'DeepTutor auto-start only supports local loopback services; start a remote/private service separately.'}
        $listener=Get-TpaiListeningProcess $deepTutorUri.Port
        if($listener){throw "DeepTutor port $($deepTutorUri.Port) already has an unhealthy process; leaving it untouched."}
        $bindHost=if($deepTutorUri.Host -eq '::1'){'::1'}else{'127.0.0.1'}
        Start-TpaiManagedProcess 'deeptutor' $deeptutor @('serve','--host',$bindHost,'--port',[string]$deepTutorUri.Port) $root
        Wait-TpaiHttp 'DeepTutor' "$deepTutorBase/health/ready" 90|Out-Null
        Wait-TpaiHttp 'DeepTutor Knowledge' "$deepTutorBase/api/knowledge-bases/health" 20|Out-Null
        Wait-TpaiHttp 'DeepTutor Books' "$deepTutorBase/api/books/health" 20|Out-Null
    }elseif($deepTutorBase){Write-Warning 'DeepTutor venv is missing; run scripts/bootstrap-local.ps1.'}
}
if(-not $SkipApi){
    if(-not $env:ConnectionStrings__DefaultConnection){throw 'ConnectionStrings__DefaultConnection chưa đặt. Không khởi động API thiếu DB mặc định.'}
    if(-not (Test-TpaiLocalDatabaseConnection $env:ConnectionStrings__DefaultConnection)){throw 'API startup is restricted to a local SQL Server and a catalog ending _Local, _Test, _Scratch, or _Disposable.'}
    $apiDll=Join-Path $root 'backend\src\TPAI.Api\bin\Debug\net8.0\TPAI.Api.dll'
    if(-not(Test-Path $apiDll)){throw 'API chưa build; chạy scripts/test-local.ps1 hoặc dotnet build trước.'}
    $apiBase=if($env:ASPNETCORE_URLS){$env:ASPNETCORE_URLS.Split(',')[0].TrimEnd('/')}else{'http://127.0.0.1:8080'}
    $apiUri=$null
    if(-not (Test-TpaiCredentialFreeHttpUri $apiBase)){throw 'ASPNETCORE_URLS must contain a valid credential-free HTTP(S) URL.'}
    $apiUri=[uri]$apiBase
    if($apiUri.Host -notin '127.0.0.1','localhost','::1'){throw 'API startup is restricted to loopback addresses.'}
    $apiPort=$apiUri.Port
    $apiStatus=Get-TpaiHttpStatus -Uri "$apiBase/health" -TimeoutMilliseconds 2000
    if($apiStatus -ge 200 -and $apiStatus -lt 300){Write-Output 'TalentPrep API already healthy.'}else{$listener=Get-TpaiListeningProcess $apiPort;if($listener){throw "API port $apiPort has an unhealthy process; leaving it untouched."};Start-TpaiManagedProcess 'api' (Get-Command dotnet).Source @($apiDll,'--urls',$apiBase) $root;Wait-TpaiHttp 'TalentPrep API' "$apiBase/health" 45|Out-Null}
    Wait-TpaiHttp 'SQL Server readiness' "$apiBase/ready" 20|Out-Null
}
if(-not $SkipFrontend){
    $vite=Join-Path $root 'frontend\node_modules\vite\bin\vite.js'
    if(-not(Test-Path $vite)){throw 'Frontend dependency missing; run scripts/bootstrap-local.ps1.'}
    $uiPort=5173
    $uiUrl="http://127.0.0.1:$uiPort"
    $uiStatus=Get-TpaiHttpStatus -Uri $uiUrl -TimeoutMilliseconds 2000
    if($uiStatus -ge 200 -and $uiStatus -lt 300){Write-Output 'TalentPrep UI already healthy.'}else{$listener=Get-TpaiListeningProcess $uiPort;if($listener){throw "UI port $uiPort has an unhealthy process; leaving it untouched."};Start-TpaiManagedProcess 'frontend' (Get-Command node).Source @($vite,'--host','127.0.0.1','--port',[string]$uiPort) (Join-Path $root 'frontend');Wait-TpaiHttp 'TalentPrep UI' $uiUrl 30|Out-Null}
}
Write-Output 'Requested local stack checks completed. Configured service URLs and credential values are not printed.'
