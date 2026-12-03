#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [switch]$Rollback,
    [string]$BackupDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$nginxRoot = 'C:\nginx'
$confRoot = Join-Path $nginxRoot 'conf'
$utf8 = New-Object Text.UTF8Encoding($false)
$names = @('sfinance-proxy.conf','sfinance-diagnostics.conf','sfinance-api-proxy.conf','sfinance-web-transport.conf','sfinance-response-rewrite.conf')
$protectedPaths = @('nginx.conf','templates\vhosts-https.conf.disabled','snippets\hrm-proxy.conf','snippets\crm-proxy.conf','snippets\http-settings.conf')
$mutex = New-Object Threading.Mutex($false,'Global\VietStarSFinanceApiDeployment')
$locked = $false

function Test-Nginx {
    $process = New-Object Diagnostics.Process
    $process.StartInfo.FileName = 'C:\nginx\nginx.exe'
    $process.StartInfo.Arguments = '-t -p C:/nginx/ -c conf/nginx.conf'
    $process.StartInfo.WorkingDirectory = 'C:\nginx'
    $process.StartInfo.UseShellExecute = $false
    $process.StartInfo.CreateNoWindow = $true
    $process.StartInfo.RedirectStandardOutput = $true
    $process.StartInfo.RedirectStandardError = $true
    try {
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $outputText = $stdout.GetAwaiter().GetResult()
        $errorText = $stderr.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) { throw "nginx -t failed: $outputText$errorText" }
        Write-Host 'nginx -t passed.'
    }
    finally { $process.Dispose() }
}
function Assert-ProtectedFiles($Snapshot) {
    foreach ($file in $Snapshot) {
        if ((Get-FileHash -LiteralPath (Join-Path $confRoot $file.RelativePath) -Algorithm SHA256).Hash -ne $file.Sha256) {
            throw "Shared configuration changed: $($file.RelativePath). No shared file was overwritten."
        }
    }
}
function Save-State($State,[string]$Path) {
    [IO.File]::WriteAllText($Path,($State | ConvertTo-Json -Depth 8),$utf8)
}
function Test-PublicWebsite {
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $handler.UseProxy = $false
    $client = New-Object Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    # Identify this diagnostic honestly; an absent User-Agent is rejected by the
    # partner on some requests. Never impersonate a browser or alter client IP.
    [void]$client.DefaultRequestHeaders.UserAgent.TryParseAdd('VietStar-SFinance-Deployment-Health/1.0')
    $client.DefaultRequestHeaders.ConnectionClose = $true
    try {
        # Graceful reload returns after signalling the master. An old worker can
        # briefly answer with the previous HTML before new workers are ready.
        $deadline = [DateTime]::UtcNow.AddSeconds(15)
        do {
            $response = $client.GetAsync('https://sfinance.smartbank.com.vn/login').GetAwaiter().GetResult()
            try {
                $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                if ([int]$response.StatusCode -ne 200) {
                    throw "Public SFinance login health check returned HTTP $([int]$response.StatusCode)."
                }
                if ($body.Contains('/__sfinance_assets_20261203_v1/_next/')) { return }
            }
            finally { $response.Dispose() }
            Start-Sleep -Milliseconds 500
        } while ([DateTime]::UtcNow -lt $deadline)
        throw 'The new SFinance worker configuration did not become ready within 15 seconds.'
    }
    finally { $client.Dispose();$handler.Dispose() }
}

try {
    try { $locked = $mutex.WaitOne(1000) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another SFinance deployment is running.' }
    if ((Get-Service -Name VietStarNginx).Status -ne 'Running') { throw 'The production Nginx service must already be running.' }
    $snapshot = @($protectedPaths | ForEach-Object {
        [pscustomobject]@{RelativePath=$_;Sha256=(Get-FileHash -LiteralPath (Join-Path $confRoot $_) -Algorithm SHA256).Hash}
    })
    $activatedBytes = @{}
    if ($Rollback) {
        if ([string]::IsNullOrWhiteSpace($BackupDirectory)) { throw 'Specify the exact deployment BackupDirectory for rollback.' }
        $backup = [IO.Path]::GetFullPath($BackupDirectory).TrimEnd('\')
        if (-not $backup.StartsWith('C:\nginx\backups\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Backup path is outside C:\nginx\backups.' }
        $statePath = Join-Path $backup 'api-deployment-state.json'
        $state = [IO.File]::ReadAllText($statePath) | ConvertFrom-Json
        if (-not $state.Active) { throw 'This release is not active.' }
        $records = @($state.Files)
        if ($records.Count -ne $names.Count -or @($records.Name | Select-Object -Unique).Count -ne $names.Count) { throw 'Invalid backup manifest.' }
        foreach ($record in $records) {
            if ($record.Name -notin $names) { throw 'Unexpected file in manifest.' }
            $live = Join-Path "$confRoot\snippets" $record.Name
            if ((Get-FileHash -LiteralPath $live -Algorithm SHA256).Hash -ne $record.AfterSha256) { throw "Later edits detected: $($record.Name). Review manually before rollback." }
            if ($record.ExistedBefore -and (Get-FileHash -LiteralPath (Join-Path "$backup\conf\snippets" $record.Name) -Algorithm SHA256).Hash -ne $record.BeforeSha256) { throw 'Backup hash mismatch.' }
            $activatedBytes[$record.Name] = [IO.File]::ReadAllBytes($live)
        }
        try {
            foreach ($record in $records) {
                $live = Join-Path "$confRoot\snippets" $record.Name
                if ($record.ExistedBefore) { Copy-Item -LiteralPath (Join-Path "$backup\conf\snippets" $record.Name) -Destination $live -Force }
                else { Remove-Item -LiteralPath $live -Force }
            }
            Assert-ProtectedFiles $snapshot
            Test-Nginx
            & 'C:\nginx\scripts\Reload-Nginx.ps1'
        }
        catch {
            $failure = $_
            foreach ($name in $names) { [IO.File]::WriteAllBytes((Join-Path "$confRoot\snippets" $name),$activatedBytes[$name]) }
            Test-Nginx
            & 'C:\nginx\scripts\Reload-Nginx.ps1'
            throw "Rollback failed; the active API configuration was recovered. $($failure.Exception.Message)"
        }
        $state.Active = $false
        $state | Add-Member -NotePropertyName RolledBackUtc -NotePropertyValue ([DateTime]::UtcNow.ToString('o')) -Force
        Save-State $state $statePath
        Write-Output 'SFinance API deployment rolled back. Refresh the website to load the restored frontend.'
        return
    }

    foreach ($name in $names) {
        if (-not (Test-Path -LiteralPath (Join-Path "$PSScriptRoot\conf" $name) -PathType Leaf)) { throw "Package file missing: $name" }
    }
    $release = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssZ') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
    $backup = Join-Path $nginxRoot ('backups\sfinance-api-' + $release)
    [void](New-Item -ItemType Directory -Path $backup -Force)
    Copy-Item -LiteralPath $confRoot -Destination (Join-Path $backup 'conf') -Recurse -Force
    $records = @($names | ForEach-Object {
        $live = Join-Path "$confRoot\snippets" $_
        $exists = Test-Path -LiteralPath $live -PathType Leaf
        [pscustomobject]@{Name=$_;ExistedBefore=$exists;BeforeSha256=$(if ($exists) {(Get-FileHash -LiteralPath $live -Algorithm SHA256).Hash} else {$null});AfterSha256=(Get-FileHash -LiteralPath (Join-Path "$PSScriptRoot\conf" $_) -Algorithm SHA256).Hash}
    })
    foreach ($record in $records) {
        if ($record.ExistedBefore -and (Get-FileHash -LiteralPath (Join-Path "$backup\conf\snippets" $record.Name) -Algorithm SHA256).Hash -ne $record.BeforeSha256) {
            throw 'Configuration changed during backup; deployment was not started.'
        }
    }
    $statePath = Join-Path $backup 'api-deployment-state.json'
    $state = [pscustomobject]@{Release=$release;CreatedUtc=[DateTime]::UtcNow.ToString('o');BackupDirectory=$backup;Active=$false;Files=$records;ProtectedFiles=$snapshot;ApiPrefix='/__sfinance_api/';AssetPrefix='/__sfinance_assets_20261203_v1/_next/';AuthenticatedBusinessVerified=$false}
    Save-State $state $statePath
    $mutationStarted = $false
    try {
        Assert-ProtectedFiles $snapshot
        $mutationStarted = $true
        foreach ($name in $names) { Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\conf" $name) -Destination (Join-Path "$confRoot\snippets" $name) -Force }
        Test-Nginx
        & 'C:\nginx\scripts\Reload-Nginx.ps1'
        Test-PublicWebsite
        Assert-ProtectedFiles $snapshot
        foreach ($record in $records) {
            if ((Get-FileHash -LiteralPath (Join-Path "$confRoot\snippets" $record.Name) -Algorithm SHA256).Hash -ne $record.AfterSha256) { throw 'Deployed file hash mismatch.' }
        }
        $state.Active = $true
        $state | Add-Member -NotePropertyName CompletedUtc -NotePropertyValue ([DateTime]::UtcNow.ToString('o')) -Force
        Save-State $state $statePath
    }
    catch {
        $failure = $_
        if ($mutationStarted) {
            foreach ($record in $records) {
                $live = Join-Path "$confRoot\snippets" $record.Name
                if ($record.ExistedBefore) { Copy-Item -LiteralPath (Join-Path "$backup\conf\snippets" $record.Name) -Destination $live -Force }
                elseif (Test-Path -LiteralPath $live -PathType Leaf) { Remove-Item -LiteralPath $live -Force }
            }
            Test-Nginx
            & 'C:\nginx\scripts\Reload-Nginx.ps1'
        }
        $state.Active = $false
        Save-State $state $statePath
        throw "Deployment failed; previous SFinance snippets were recovered. $($failure.Exception.Message)"
    }
    [pscustomobject]@{Active=$state.Active;BackupDirectory=$backup;ChangedFiles=$names;ApiPrefix=$state.ApiPrefix;AssetPrefix=$state.AssetPrefix;SharedConfigurationUnchanged=$true;AuthenticatedBusinessVerified=$false} | ConvertTo-Json -Depth 4
}
finally {
    if ($locked) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
