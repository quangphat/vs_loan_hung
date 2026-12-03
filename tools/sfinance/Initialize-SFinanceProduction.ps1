param([Parameter(Mandatory=$true)][string]$PublishedDirectory)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$taskStage = [IO.Path]::GetFullPath($PublishedDirectory).TrimEnd('\')
$taskAllowedStage = [IO.Path]::GetFullPath((Join-Path $taskRoot '.verification\publish')) + '\'
$taskDestination = 'C:\Users\Administrator\Desktop\sfinance-gateway'
$taskSiteName = 'sfinance-gateway'
$taskHostname = 'sfinance.smartbank.com.vn'
if (-not $taskStage.StartsWith($taskAllowedStage,[StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected gateway artifact directory.' }
if (Test-Path -LiteralPath $taskDestination) {
    if (-not (Test-Path -LiteralPath (Join-Path $taskDestination 'app_offline.htm'))) { throw 'The gateway destination already exists; review it before updating.' }
    foreach ($taskExisting in Get-ChildItem -LiteralPath $taskDestination -File -Recurse) {
        $taskRelative = $taskExisting.FullName.Substring($taskDestination.Length + 1)
        if ($taskRelative -eq 'app_offline.htm') { continue }
        $taskExpected = Join-Path $taskStage $taskRelative
        if (-not (Test-Path -LiteralPath $taskExpected -PathType Leaf) -or (Get-FileHash -LiteralPath $taskExpected -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $taskExisting.FullName -Algorithm SHA256).Hash) { throw 'Existing gateway files do not match this prepared artifact.' }
    }
}
foreach ($taskRequired in @('SFinance.Gateway.dll','web.config','appsettings.json','appsettings.Production.json')) {
    if (-not (Test-Path -LiteralPath (Join-Path $taskStage $taskRequired) -PathType Leaf)) { throw 'The gateway package is incomplete.' }
}
if (Get-ChildItem -LiteralPath $taskStage -Recurse -File | Where-Object { $_.Name -eq 'appsettings.Development.json' -or $_.Extension -eq '.cs' }) {
    throw 'Development configuration and source files cannot be deployed.'
}
$taskOptions = (Get-Content -LiteralPath (Join-Path $taskStage 'appsettings.Production.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
if ($taskOptions.AllowedHosts -ne $taskHostname -or $taskOptions.SFinanceGateway.PublicOrigin -ne ('https://' + $taskHostname + '/') -or
    $taskOptions.SFinanceGateway.Enabled -ne $false -or $taskOptions.SFinanceGateway.LocalFacadeEnabled -ne $false -or
    $taskOptions.SFinanceGateway.CompatibilityConfirmed -ne $false -or $taskOptions.SFinanceGateway.CookiePolicyReviewed -ne $false) {
    throw 'Initial gateway configuration must remain disabled and isolated to the selected hostname.'
}
[xml]$taskWebConfig = Get-Content -LiteralPath (Join-Path $taskStage 'web.config') -Encoding UTF8
$taskEnvironment = $taskWebConfig.configuration.location.'system.webServer'.aspNetCore.environmentVariables.environmentVariable |
    Where-Object { $_.name -eq 'ASPNETCORE_ENVIRONMENT' }
if ($taskEnvironment.value -ne 'Production') { throw 'The deployed gateway must explicitly use Production.' }
Add-Type -Path (Join-Path $env:windir 'system32\inetsrv\Microsoft.Web.Administration.dll')
$taskManager = New-Object Microsoft.Web.Administration.ServerManager
$taskCommitted = $false
$taskCrmSettings = 'C:\Users\Administrator\Desktop\shbfiance\App_Data\SFinance\appsettings.Production.json'
$taskCrmBackup = $null
try {
    if ($taskManager.Sites[$taskSiteName] -or $taskManager.ApplicationPools[$taskSiteName]) { throw 'The gateway IIS site or pool already exists.' }
    if (@($taskManager.Sites | ForEach-Object { $_.Bindings } | Where-Object { $_.Host -eq $taskHostname }).Count -gt 0) { throw 'The gateway hostname already has an IIS binding.' }
    $taskCrm = $taskManager.Sites['smbfinace']
    if (-not $taskCrm) { throw 'The expected CRM site was not found.' }
    $taskCrmBindings = @($taskCrm.Bindings | ForEach-Object { $_.Protocol + ' ' + $_.BindingInformation }) -join '|'
    $taskCrmState = $taskCrm.State.ToString()
    $taskRelease = [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(7)).ToString('yyyyMMdd-HHmmss')
    $taskIisBackup = 'SFinanceSmartBank-' + $taskRelease
    & (Join-Path $env:windir 'system32\inetsrv\appcmd.exe') add backup $taskIisBackup
    if ($LASTEXITCODE -ne 0) { throw 'IIS configuration backup failed.' }
    New-Item -ItemType Directory -Path $taskDestination -Force | Out-Null
    & robocopy.exe $taskStage $taskDestination /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw 'Gateway artifact copy failed.' }
    foreach ($taskFile in Get-ChildItem -LiteralPath $taskStage -File -Recurse) {
        $taskRelative = $taskFile.FullName.Substring($taskStage.Length + 1)
        $taskTarget = Join-Path $taskDestination $taskRelative
        if ((Get-FileHash -LiteralPath $taskFile.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $taskTarget -Algorithm SHA256).Hash) { throw 'Gateway artifact verification failed.' }
    }
    $taskOffline = @'
<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex,nofollow"><title>Truy cập SFinance</title><style>body{margin:0;background:#f4f7f8;color:#20343c;font:16px/1.7 "Segoe UI",sans-serif;display:grid;place-items:center;min-height:100vh}main{max-width:560px;margin:24px;padding:36px;border:1px solid #e7edef;border-radius:16px;background:white}small{color:#176b55;font-weight:700;letter-spacing:2px}h1{font-size:26px;line-height:1.3}p{color:#5c707a}</style></head><body><main><small>SMARTBANK</small><h1>Truy cập SFinance</h1><p>Kênh truy cập đang được chuẩn bị. Vui lòng liên hệ quản trị viên để được hỗ trợ.</p></main></body></html>
'@
    [IO.File]::WriteAllText((Join-Path $taskDestination 'app_offline.htm'),$taskOffline,[Text.Encoding]::UTF8)
    if (Test-Path -LiteralPath $taskCrmSettings) {
        $taskBackupDirectory = Join-Path $taskRoot ('.verification\deploy-backups\sfinance-smartbank-' + $taskRelease)
        New-Item -ItemType Directory -Path $taskBackupDirectory -Force | Out-Null
        $taskCrmBackup = Join-Path $taskBackupDirectory 'crm-appsettings.Production.json'
        Copy-Item -LiteralPath $taskCrmSettings -Destination $taskCrmBackup
        $taskCrmOptions = Get-Content -LiteralPath $taskCrmSettings -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($taskCrmOptions.SFinance.Enabled -ne $false -or $taskCrmOptions.SFinance.AccessMode -ne 'Disabled') { throw 'CRM SFinance access must remain disabled during preparation.' }
        $taskCrmOptions.SFinance | Add-Member -NotePropertyName GatewayOrigin -NotePropertyValue ('https://' + $taskHostname + '/') -Force
        $taskCrmOptions.SFinance.PartnerApprovalConfirmed = $true
        $taskCrmOptions.SFinance.EgressWhitelistConfirmed = $true
        $taskCrmOptions | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $taskCrmSettings -Encoding UTF8
    }
    $taskPool = $taskManager.ApplicationPools.Add($taskSiteName)
    $taskPool.ManagedRuntimeVersion = ''
    $taskPool.ManagedPipelineMode = [Microsoft.Web.Administration.ManagedPipelineMode]::Integrated
    $taskPool.ProcessModel.IdentityType = [Microsoft.Web.Administration.ProcessModelIdentityType]::ApplicationPoolIdentity
    $taskPool.Enable32BitAppOnWin64 = $false
    $taskSite = $taskManager.Sites.Add($taskSiteName,'http',('*:80:' + $taskHostname),$taskDestination)
    $taskSite.ServerAutoStart = $true
    $taskSite.Applications['/'].ApplicationPoolName = $taskSiteName
    $taskSite.LogFile.Enabled = $false
    $taskSite.TraceFailedRequestsLogging.Enabled = $false
    $taskManager.CommitChanges()
    $taskCommitted = $true
    $taskManager.Dispose()
    $taskManager = New-Object Microsoft.Web.Administration.ServerManager
    $taskPool = $taskManager.ApplicationPools[$taskSiteName]
    $taskSite = $taskManager.Sites[$taskSiteName]
    $taskAcl = Get-Acl -LiteralPath $taskDestination
    $taskReadRule = New-Object Security.AccessControl.FileSystemAccessRule(('IIS AppPool\' + $taskSiteName),'ReadAndExecute','ContainerInherit,ObjectInherit','None','Allow')
    $taskAcl.SetAccessRule($taskReadRule)
    Set-Acl -LiteralPath $taskDestination -AclObject $taskAcl
    if ($taskPool.State -ne [Microsoft.Web.Administration.ObjectState]::Started) { $taskPool.Start() | Out-Null }
    if ($taskSite.State -ne [Microsoft.Web.Administration.ObjectState]::Started) { $taskSite.Start() | Out-Null }
    $taskCurrentCrmBindings = @($taskManager.Sites['smbfinace'].Bindings | ForEach-Object { $_.Protocol + ' ' + $_.BindingInformation }) -join '|'
    if ($taskCrmBindings -ne $taskCurrentCrmBindings -or $taskCrmState -ne $taskManager.Sites['smbfinace'].State.ToString()) { throw 'CRM bindings or state unexpectedly changed.' }
    $taskReport = [ordered]@{ Hostname=$taskHostname; Site=$taskSiteName; Destination=$taskDestination; Stage=$taskStage; IisBackup=$taskIisBackup; CrmSettingsBackup=$taskCrmBackup; ForwardingEnabled=$false; OfflinePage=$true; HttpsConfigured=$false; AllowedClientNetworks=@($taskOptions.SFinanceGateway.AllowedClientNetworks); CrmBindingsPreserved=$true; GatewayAccessLoggingEnabled=$false }
    $taskReport | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskRoot '.verification\sfinance-smartbank-deployment.json') -Encoding UTF8
    $taskReport | ConvertTo-Json -Depth 5
}
catch {
    if ($taskCommitted) {
        $taskRollback = New-Object Microsoft.Web.Administration.ServerManager
        try {
            $taskNewSite = $taskRollback.Sites[$taskSiteName]
            if ($taskNewSite) { $taskRollback.Sites.Remove($taskNewSite) }
            $taskNewPool = $taskRollback.ApplicationPools[$taskSiteName]
            if ($taskNewPool) { $taskRollback.ApplicationPools.Remove($taskNewPool) }
            $taskRollback.CommitChanges()
        } finally { $taskRollback.Dispose() }
    }
    if ($taskCrmBackup -and (Test-Path -LiteralPath $taskCrmBackup)) { Copy-Item -LiteralPath $taskCrmBackup -Destination $taskCrmSettings -Force }
    throw
}
finally { $taskManager.Dispose() }
