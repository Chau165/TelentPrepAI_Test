[CmdletBinding()]
param([switch]$DryRun,[switch]$InstallOllamaModel)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1')
$root=Get-TpaiLocalRoot
$vendor=Join-Path $root 'vendor\deeptutor'
$runtime=Join-Path $root '.local\runtime'
$deepTutorHome=Join-Path $runtime 'deeptutor\home'
$preserveExternalHome=$false
$envFile=Join-Path $root '.env.local'
$setupConfig=Join-Path $runtime 'deeptutor\setup.json'
foreach($path in @((Join-Path $root '.local\secrets'),(Join-Path $runtime 'deeptutor'),(Join-Path $runtime 'ollama\models'),(Join-Path $root '.local\data\staging'),(Join-Path $root '.local\logs'),(Join-Path $root '.local\processes'))){if(-not $DryRun){New-Item -ItemType Directory -Path $path -Force|Out-Null}}
if($DryRun){
    @(
        "dotnet restore `"$(Join-Path $root 'backend\TalentPrepAI.sln')`"",
        "npm ci --prefix `"$(Join-Path $root 'frontend')`"",
        "py -3.11 -m venv `"$(Join-Path $runtime 'deeptutor\venv')`"",
        "pip install -r `"$(Join-Path $vendor 'requirements\full.txt')`"",
        "pip install -e `"$vendor`" --no-deps",
        "deeptutor config apply <generated-setup.json> --home <runtime-home> --check"
    )|ForEach-Object{Write-Output "PLAN: $_"}
    Write-Output 'No database, runtime, model, or user data is changed in DryRun mode.'
    exit 0
}
if(-not(Test-Path $envFile)){Copy-Item (Join-Path $root '.env.example') $envFile;Write-Warning 'Đã tạo .env.local từ template. Hãy tự điền credential riêng; script không tạo/chia sẻ mật khẩu.'}
Import-TpaiLocalEnvironment
if($env:DEEPTUTOR_HOME){
    $deepTutorHome=[IO.Path]::GetFullPath($env:DEEPTUTOR_HOME)
    if(-not (Test-TpaiPathWithin $deepTutorHome $runtime)){
        Write-Warning 'Giữ DEEPTUTOR_HOME ngoài workspace; state/KB hiện hữu không bị di chuyển hoặc xóa.'
        $preserveExternalHome=$true
    }
}else{$env:DEEPTUTOR_HOME=$deepTutorHome}
$preserveExistingHome=Test-Path -LiteralPath $deepTutorHome
$portableModels=Join-Path $runtime 'ollama\models'
if($env:OLLAMA_MODELS){
    if(-not (Test-TpaiPathWithin $env:OLLAMA_MODELS $runtime)){Write-Warning 'Giữ OLLAMA_MODELS bên ngoài workspace; không di chuyển model.'}
}else{$env:OLLAMA_MODELS=$portableModels}
$env:DEEPTUTOR_SETUP_LLM_KEY=$env:NINEROUTER_API_KEY
$env:DEEPTUTOR_HOME=$deepTutorHome
$deeptutorModel=$env:NineRouter__ComboModel
$nineRouterBaseUrl=$env:NineRouter__BaseUrl
if($env:ACADEMIC_BOOTSTRAP_PASSWORD -or $env:AcademicAuth__BootstrapEmail -or $env:AcademicAuth__BootstrapManager -eq 'true' -or $env:AcademicAuth__BootstrapManager -eq '1'){
    throw 'Application manager bootstrap is disabled in this release. Provision roles and the first manager only through an approved DBA process.'
}
dotnet restore (Join-Path $root 'backend\TalentPrepAI.sln')
if($LASTEXITCODE -ne 0){throw 'dotnet restore failed.'}
npm ci --prefix (Join-Path $root 'frontend')
if($LASTEXITCODE -ne 0){throw 'npm ci failed.'}
$venv=Join-Path $runtime 'deeptutor\venv'
$python=Get-Command py -ErrorAction SilentlyContinue
if(-not $python){throw 'Python launcher `py` is required to create a fresh Python 3.11 venv.'}
py -3.11 -m venv $venv
if($LASTEXITCODE -ne 0){throw 'Python 3.11 venv creation failed.'}
$pip=Join-Path $venv 'Scripts\pip.exe'
& $pip install -r (Join-Path $vendor 'requirements\full.txt')
if($LASTEXITCODE -ne 0){throw 'DeepTutor pinned full-module dependencies installation failed.'}
& $pip install -e $vendor --no-deps
if($LASTEXITCODE -ne 0){throw 'DeepTutor source installation failed.'}
if($preserveExternalHome){
    Write-Output 'External DeepTutor home preserved; automatic settings changes skipped.'
}elseif($preserveExistingHome){
    Write-Output 'Existing DeepTutor home preserved; automatic provider configuration skipped.'
}else{
    New-Item -ItemType Directory -Path $deepTutorHome -Force|Out-Null
    $env:DEEPTUTOR_HOME=$deepTutorHome
    if(-not $env:NINEROUTER_API_KEY -or -not $deeptutorModel){
        Write-Warning 'Set private NINEROUTER_API_KEY and NineRouter__ComboModel values before configuring the DeepTutor LLM provider.'
    }else{
        if(-not (Test-TpaiCredentialFreeHttpUri $nineRouterBaseUrl)) { throw 'Set a valid NineRouter__BaseUrl without credentials, query, or fragment.' }
        $routerUri=[uri]$nineRouterBaseUrl
        if($routerUri.Host -notin '127.0.0.1','localhost','::1' -and $routerUri.Scheme -ne 'https'){throw 'Remote NineRouter endpoints must use HTTPS.'}
        if($deeptutorModel -notmatch '^[A-Za-z0-9._:/-]+$') { throw 'NineRouter__ComboModel contains unsupported characters.' }
        $ollamaBaseUrl=$env:Ollama__BaseUrl
        if(-not (Test-TpaiCredentialFreeHttpUri $ollamaBaseUrl)){throw 'Set a valid Ollama__BaseUrl without credentials, query, or fragment.'}
        $ollamaUri=[uri]$ollamaBaseUrl
        if($ollamaUri.Host -notin '127.0.0.1','localhost','::1' -and $ollamaUri.Scheme -ne 'https'){throw 'Remote embedding endpoints must use HTTPS.'}
        $setup = [ordered]@{
            llm = [ordered]@{ provider='custom'; model=$deeptutorModel; base_url=$nineRouterBaseUrl; api_key_env='DEEPTUTOR_SETUP_LLM_KEY'; api_format='openai_chat' }
            embedding = [ordered]@{ provider='ollama'; model='nomic-embed-text'; base_url=$ollamaBaseUrl; dimension=768 }
            system = [ordered]@{ backend_port=8001 }
        }
        $setupJson = ConvertTo-Json -InputObject $setup -Depth 5
        [IO.File]::WriteAllText($setupConfig, $setupJson, [Text.UTF8Encoding]::new($false))
        $deeptutor=Join-Path $venv 'Scripts\deeptutor.exe'
        if(-not(Test-Path $deeptutor)){throw 'DeepTutor CLI missing after installation.'}
        $setupCheck=& $deeptutor config apply $setupConfig --home $deepTutorHome --check 2>&1
        if($LASTEXITCODE -ne 0){throw 'DeepTutor configuration validation failed; inspect local output without sharing credentials.'}
        $apply=& $deeptutor config apply $setupConfig --home $deepTutorHome 2>&1
        if($LASTEXITCODE -ne 0){throw 'DeepTutor configuration apply failed; inspect the local process output without sharing credentials.'}
        Write-Output 'DeepTutor provider profiles saved under its private runtime settings; no key is stored in source.'
    }
}
if($InstallOllamaModel){$ollamaBaseUrl=$env:Ollama__BaseUrl;if(-not (Test-TpaiCredentialFreeHttpUri $ollamaBaseUrl)){throw 'Set a credential-free Ollama__BaseUrl before explicitly downloading a model.'};$ollamaUri=[uri]$ollamaBaseUrl;if($ollamaUri.Host -notin '127.0.0.1','localhost','::1' -and $ollamaUri.Scheme -ne 'https'){throw 'Remote embedding endpoints must use HTTPS.'};$ollama=Get-Command ollama -ErrorAction SilentlyContinue;if(-not $ollama){$ollamaPath=Join-Path $runtime 'ollama\ollama.exe';if(Test-Path $ollamaPath){$ollama=$ollamaPath}else{throw 'Ollama must be installed separately; the model is not downloaded.'}};$previousOllamaHost=$env:OLLAMA_HOST;try{$env:OLLAMA_HOST=$ollamaUri.GetLeftPart([System.UriPartial]::Authority);& $ollama pull nomic-embed-text;if($LASTEXITCODE -ne 0){throw 'Ollama model download failed.'}}finally{$env:OLLAMA_HOST=$previousOllamaHost}}
Write-Output 'Bootstrap hoàn tất. Script không tạo DB, không chạy migration, không tạo user và không tải model trừ khi truyền -InstallOllamaModel.'
