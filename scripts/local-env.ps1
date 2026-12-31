function Import-TpaiLocalEnvironment {
    $root = Split-Path -Parent $PSScriptRoot
    $envFile = Join-Path $root '.env.local'
    if (-not (Test-Path -LiteralPath $envFile)) { return }
    foreach ($line in Get-Content -LiteralPath $envFile) {
        $entry = $line.Trim()
        if (-not $entry -or $entry.StartsWith('#')) { continue }
        $parts = $entry -split '=', 2
        if ($parts.Count -ne 2) { continue }
        $key = $parts[0].Trim()
        if ($key -notmatch '^[A-Za-z_][A-Za-z0-9_]*$') { continue }
        if ($null -ne [Environment]::GetEnvironmentVariable($key, 'Process')) { continue }
        $value = $parts[1].Trim()
        if (($value.StartsWith('"') -and $value.EndsWith('"')) -or ($value.StartsWith("'") -and $value.EndsWith("'"))) {
            $value = $value.Substring(1, $value.Length - 2)
        }
        [Environment]::SetEnvironmentVariable($key, $value, 'Process')
    }
}

function Get-TpaiLocalRoot {
    Split-Path -Parent $PSScriptRoot
}

function Test-TpaiPathWithin([string]$Path, [string]$Root) {
    if ([string]::IsNullOrWhiteSpace($Path) -or [string]::IsNullOrWhiteSpace($Root)) { return $false }
    try {
        $rootPath = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        $candidate = [IO.Path]::GetFullPath($Path)
        return $candidate.StartsWith($rootPath, [StringComparison]::OrdinalIgnoreCase)
    } catch { return $false }
}

function Test-TpaiLocalDatabaseConnection([string]$ConnectionString) {
    if ([string]::IsNullOrWhiteSpace($ConnectionString)) { return $false }
    try {
        $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($ConnectionString)
        $server = $builder.DataSource.Trim()
        $database = $builder.InitialCatalog.Trim()
        $localServer = $server -match '^(?i:\(localdb\)|localhost|127\.0\.0\.1|\.)(?:\\[^,]+)?(?:,\d+)?$'
        return $localServer -and (
            $database -match '(?i)_(local|test|scratch|disposable)$' -or
            $database -ceq 'TalentPrepAI_Review_3NF'
        )
    } catch { return $false }
}

function Test-TpaiReadOnlySmokeConnection([string]$ConnectionString) {
    if ([string]::IsNullOrWhiteSpace($ConnectionString)) { return $false }
    try {
        $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($ConnectionString)
        return $builder.DataSource.Trim() -match '^(?i:\(localdb\))(?:\\[^,]+)?(?:,\d+)?$' -and
            $builder.InitialCatalog.Trim().EndsWith('_Test', [StringComparison]::OrdinalIgnoreCase) -and
            $builder.ApplicationIntent -eq [System.Data.SqlClient.ApplicationIntent]::ReadOnly -and
            $builder.IntegratedSecurity -and [string]::IsNullOrEmpty($builder.Password)
    } catch { return $false }
}

function Test-TpaiCredentialFreeHttpUri([string]$Value) {
    $uri = $null
    return [uri]::TryCreate($Value, [UriKind]::Absolute, [ref]$uri) -and $uri.Scheme -in 'http','https' -and -not [string]::IsNullOrWhiteSpace($uri.Host) -and $uri.Port -gt 0 -and -not $uri.UserInfo -and -not $uri.Query -and -not $uri.Fragment
}

function Wait-TpaiHttp([string]$Name, [string]$Uri, [int]$TimeoutSeconds = 30) {
    $until = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        try {
            $status = Get-TpaiHttpStatus -Uri $Uri -TimeoutMilliseconds 3000
            if ($status -ge 200 -and $status -lt 300) {
                Write-Output "$Name ready (HTTP $status)"
                return $status
            }
        } catch { }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $until)
    throw "$Name did not become ready within $TimeoutSeconds seconds."
}

function Get-TpaiHttpStatus([string]$Uri, [int]$TimeoutMilliseconds = 4000) {
    $request = [System.Net.HttpWebRequest]::Create($Uri)
    $request.Method = 'GET'
    $request.Timeout = $TimeoutMilliseconds
    $request.ReadWriteTimeout = $TimeoutMilliseconds
    try {
        $response = $request.GetResponse()
    } catch [System.Net.WebException] {
        $response = $_.Exception.Response
        if (-not $response) { return 0 }
    }
    try { return [int]$response.StatusCode } finally { $response.Close() }
}

function Get-TpaiListeningProcess([int]$Port) {
    Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue | Select-Object -First 1
}

function Start-TpaiManagedProcess([string]$Name, [string]$FilePath, [string[]]$ArgumentList, [string]$WorkingDirectory) {
    $root = Get-TpaiLocalRoot
    $state = Join-Path $root '.local\processes'
    $pidFile = Join-Path $state "$Name.pid"
    if (Test-Path -LiteralPath $pidFile) {
        $oldPid = 0
        if ([int]::TryParse((Get-Content -LiteralPath $pidFile -Raw).Trim(), [ref]$oldPid) -and (Get-Process -Id $oldPid -ErrorAction SilentlyContinue)) {
            Write-Output "$Name already managed (pid $oldPid)."
            return
        }
        Remove-Item -LiteralPath $pidFile -Force
    }
    $log = Join-Path $root ".local\logs\$Name.log"
    $errorLog = Join-Path $root ".local\logs\$Name.err.log"
    $process = Start-Process -FilePath $FilePath -ArgumentList $ArgumentList -WorkingDirectory $WorkingDirectory -RedirectStandardOutput $log -RedirectStandardError $errorLog -PassThru -WindowStyle Hidden
    Set-Content -LiteralPath $pidFile -Value $process.Id -NoNewline
    Write-Output "$Name started (pid $($process.Id))."
}
