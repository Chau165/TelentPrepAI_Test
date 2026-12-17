[CmdletBinding()]
param([switch]$RunSqlServerReadOnlySmoke,[switch]$RunSqlServerCrudSmoke)
$ErrorActionPreference='Stop'
if($RunSqlServerReadOnlySmoke -and $RunSqlServerCrudSmoke){throw 'Run the read-only and destructive CRUD smokes separately.'}
$inheritedCrudOptIn=[Environment]::GetEnvironmentVariable('TPAI_RUN_SQLSERVER_CRUD','Process')
$inheritedReadOnlyOptIn=[Environment]::GetEnvironmentVariable('TPAI_RUN_SQLSERVER_READONLY','Process')
$root=Split-Path -Parent $PSScriptRoot
$buildOutput=Join-Path $env:LOCALAPPDATA 'Temp\opencode\tpai-test-bin\'
. (Join-Path $PSScriptRoot 'local-env.ps1')
if(-not (Test-TpaiLocalDatabaseConnection 'Server=(localdb)\MSSQLLocalDB;Database=TalentPrepAI_Test;Trusted_Connection=True')){throw 'LocalDB safety self-check failed.'}
if(Test-TpaiLocalDatabaseConnection 'Server=localhost;Database=TalentPrepAI_Review;Trusted_Connection=True'){throw 'Review database safety self-check failed.'}
if(Test-TpaiLocalDatabaseConnection 'Server=db.example.com;Database=TalentPrepAI_Test;User Id=test;Password=test'){throw 'Remote database safety self-check failed.'}
if(-not (Test-TpaiReadOnlySmokeConnection 'Server=(localdb)\MSSQLLocalDB;Database=TalentPrepAI_Test;Trusted_Connection=True;ApplicationIntent=ReadOnly') -or (Test-TpaiReadOnlySmokeConnection 'Server=(localdb)\MSSQLLocalDB;Database=TalentPrepAI_Review;Trusted_Connection=True;ApplicationIntent=ReadOnly') -or (Test-TpaiReadOnlySmokeConnection 'Server=localhost;Database=TalentPrepAI_Test;Trusted_Connection=True;ApplicationIntent=ReadOnly') -or (Test-TpaiReadOnlySmokeConnection 'Server=(localdb)\MSSQLLocalDB;Database=TalentPrepAI_Test;User Id=test;Password=test;ApplicationIntent=ReadOnly')){throw 'Read-only SQL smoke target safety self-check failed.'}
if(-not (Test-TpaiCredentialFreeHttpUri 'http://127.0.0.1:8001') -or (Test-TpaiCredentialFreeHttpUri 'https://user:pass@example.test') -or (Test-TpaiCredentialFreeHttpUri 'https://example.test/?token=secret') -or (Test-TpaiCredentialFreeHttpUri 'https:///missing-host') -or (Test-TpaiCredentialFreeHttpUri 'https://example.test:0')){throw 'Credential-free endpoint validation self-check failed.'}
if(-not (Test-TpaiPathWithin (Join-Path $root '.local\runtime\deeptutor\home') (Join-Path $root '.local')) -or (Test-TpaiPathWithin (Join-Path $root '.local-backup\deeptutor\home') (Join-Path $root '.local'))){throw 'Runtime path-boundary self-check failed.'}
Import-TpaiLocalEnvironment
[Environment]::SetEnvironmentVariable('TPAI_RUN_SQLSERVER_CRUD',$null,'Process')
[Environment]::SetEnvironmentVariable('TPAI_RUN_SQLSERVER_READONLY',$null,'Process')
if(-not $env:TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING){$env:TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING=$null}
Push-Location $root
try{
    dotnet restore backend/TalentPrepAI.sln
    if($LASTEXITCODE -ne 0){throw 'dotnet restore failed.'}
    dotnet build backend/TalentPrepAI.sln --no-restore --verbosity quiet "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false
    if($LASTEXITCODE -ne 0){throw 'dotnet build failed.'}
    dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --verbosity quiet "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false
    if($LASTEXITCODE -ne 0){throw 'dotnet tests failed.'}
    dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'FullyQualifiedName~SqlServer_CrudFlow_AcademicConfig_AndMaterialScopeCheck' --verbosity quiet "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false
    if($LASTEXITCODE -ne 0){throw 'CRUD test opt-in skip verification failed.'}
    if($RunSqlServerReadOnlySmoke){$connectionString=$env:TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING;if(-not (Test-TpaiReadOnlySmokeConnection $connectionString)){throw 'Read-only empty-catalog verification requires Windows-authenticated ApplicationIntent=ReadOnly and a LocalDB catalog ending _Test.'};$env:TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING=$connectionString;$env:TPAI_RUN_SQLSERVER_READONLY='1';dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'Category=SqlServerReadOnly' --verbosity quiet "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false;if($LASTEXITCODE -ne 0){throw 'SQL Server read-only smoke failed.'}}
    if($RunSqlServerCrudSmoke){$connectionString=$env:TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING;if(-not $connectionString){throw 'Set TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING to a LocalDB disposable database ending _Test.'};$builder=[System.Data.SqlClient.SqlConnectionStringBuilder]::new($connectionString);if(-not $builder.InitialCatalog.EndsWith('_Test',[StringComparison]::OrdinalIgnoreCase) -or -not $builder.DataSource.StartsWith('(localdb)',[StringComparison]::OrdinalIgnoreCase) -or $builder.ApplicationIntent -eq [System.Data.SqlClient.ApplicationIntent]::ReadOnly){throw 'Refusing CRUD test unless target is a writable LocalDB catalog ending _Test.'};$env:TPAI_TEST_SQLSERVER_CONNECTION_STRING=$connectionString;$env:TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING=$connectionString;$env:TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING=$connectionString;$env:TPAI_RUN_SQLSERVER_CRUD='1';$env:TPAI_RUN_SQLSERVER_READONLY='1';dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'Category=SqlServerCrud|Category=SqlServerReadOnly' --verbosity quiet "-p:BaseOutputPath=$buildOutput" -p:UseAppHost=false;if($LASTEXITCODE -ne 0){throw 'SQL Server CRUD smoke failed.'}}
    npm test --prefix frontend -- --reporter=dot
    if($LASTEXITCODE -ne 0){throw 'Frontend tests failed.'}
    npm run build --prefix frontend
    if($LASTEXITCODE -ne 0){throw 'Frontend build failed.'}
    Write-Output 'Regression suite completed. Database tests only run when their explicit, safety-gated switches are supplied.'
}finally{[Environment]::SetEnvironmentVariable('TPAI_RUN_SQLSERVER_CRUD',$inheritedCrudOptIn,'Process');[Environment]::SetEnvironmentVariable('TPAI_RUN_SQLSERVER_READONLY',$inheritedReadOnlyOptIn,'Process');Pop-Location}
