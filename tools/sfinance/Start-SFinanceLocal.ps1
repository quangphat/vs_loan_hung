$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$taskState = Join-Path $taskRoot '.verification\sfinance-local'
New-Item -ItemType Directory -Path $taskState -Force | Out-Null
$taskGatewayHost = 'sfinance-gateway.localhost'
$taskCert = Get-ChildItem Cert:\LocalMachine\My | Where-Object {
    $_.Subject -eq ('CN=' + $taskGatewayHost) -and $_.FriendlyName -eq 'VietStar SFinance local development' -and
    $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays(1)
} | Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $taskCert) {
    $taskCert = New-SelfSignedCertificate -DnsName @($taskGatewayHost,'localhost') -CertStoreLocation Cert:\LocalMachine\My `
        -FriendlyName 'VietStar SFinance local development' -Type SSLServerAuthentication -KeyAlgorithm RSA -KeyLength 2048 `
        -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddDays(30)
}
$taskPublicCert = Join-Path $taskState 'localhost-public.cer'
Export-Certificate -Cert $taskCert -FilePath $taskPublicCert -Force | Out-Null
if (-not (Test-Path -LiteralPath ('Cert:\CurrentUser\Root\' + $taskCert.Thumbprint))) {
    Import-Certificate -FilePath $taskPublicCert -CertStoreLocation Cert:\CurrentUser\Root | Out-Null
}

# Only add a new local hostname; never replace existing hosts mappings.
$taskHostsPath = Join-Path $env:WINDIR 'System32\drivers\etc\hosts'
$taskHosts = [IO.File]::ReadAllText($taskHostsPath)
if ($taskHosts -notmatch '(?im)^\s*127\.0\.0\.1\s+sfinance-gateway\.localhost(?:\s|$)') {
    if ($taskHosts -match '(?im)^[^#\r\n]*\bsfinance-gateway\.localhost\b') { throw 'The gateway hostname already has a different hosts mapping.' }
    Copy-Item -LiteralPath $taskHostsPath -Destination (Join-Path $taskState 'hosts.before') -Force
    [IO.File]::AppendAllText($taskHostsPath,"`r`n127.0.0.1 sfinance-gateway.localhost # VietStar SFinance local development`r`n",[Text.Encoding]::ASCII)
}

# HTTP.sys uses the machine certificate store; HTTPS is bound to loopback only.
$taskSslBinding = & netsh http show sslcert ipport=127.0.0.1:5443
if ($LASTEXITCODE -ne 0) {
    & netsh http add sslcert ipport=127.0.0.1:5443 ('certhash=' + $taskCert.Thumbprint) 'appid={79077080-E0CE-4E63-BE8B-A28F11011B98}' certstorename=MY | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the local HTTPS certificate binding.' }
} elseif (($taskSslBinding -join ' ') -notmatch $taskCert.Thumbprint) {
    throw 'Port 5443 already has a different SSL certificate binding; it was left unchanged.'
}

$taskConfigPath = Join-Path $taskState 'applicationhost.config'
[xml]$taskConfig = Get-Content -LiteralPath (Join-Path ${env:ProgramFiles} 'IIS Express\AppServer\applicationhost.config')
$taskSite = $taskConfig.configuration.'system.applicationHost'.sites.site
$taskSite.SetAttribute('name','VietStarCrmLocal')
$taskSite.application.virtualDirectory.SetAttribute('physicalPath',(Join-Path $taskRoot 'VS_LOAN.Core.Web'))
$taskBindings = $taskSite.SelectSingleNode('bindings')
$taskBindings.RemoveAll()
foreach ($taskProtocol in @('http','https')) {
    $taskBinding = $taskConfig.CreateElement('binding')
    $taskBinding.SetAttribute('protocol',$taskProtocol)
    $taskBinding.SetAttribute('bindingInformation', $(if ($taskProtocol -eq 'http') {'127.0.0.1:5056:localhost'} else {'127.0.0.1:5443:localhost'}))
    $taskBindings.AppendChild($taskBinding) | Out-Null
}
$taskConfig.Save($taskConfigPath)

$taskDotnet = Join-Path $taskRoot '.verification\dotnet10\dotnet.exe'
if (-not (Test-Path -LiteralPath $taskDotnet)) { $taskDotnet = (Get-Command dotnet -ErrorAction Stop).Source }
$taskGatewayDll = Join-Path $taskRoot 'SFinance.Gateway\bin\Release\net10.0\SFinance.Gateway.dll'
if (-not (Test-Path -LiteralPath $taskGatewayDll)) { throw 'Build SFinance.Gateway in Release before starting.' }

# Stop only development processes owned by this workspace; do not touch IIS Production.
foreach ($taskProcess in Get-CimInstance Win32_Process -Filter "Name='iisexpress.exe'") {
    if ($taskProcess.CommandLine.Contains((Join-Path $taskRoot 'VS_LOAN.Core.Web')) -or $taskProcess.CommandLine.Contains($taskConfigPath)) {
        Stop-Process -Id $taskProcess.ProcessId
    }
}
foreach ($taskProcess in Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'") {
    if ($taskProcess.CommandLine -and $taskProcess.CommandLine.Contains($taskGatewayDll)) { Stop-Process -Id $taskProcess.ProcessId }
}
$env:SFINANCE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
Remove-Item Env:SFinanceGateway__Enabled -ErrorAction SilentlyContinue
$taskGateway = Start-Process -FilePath $taskDotnet -ArgumentList $taskGatewayDll -WorkingDirectory (Join-Path $taskRoot 'SFinance.Gateway') -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $taskState 'gateway.stdout.log') -RedirectStandardError (Join-Path $taskState 'gateway.stderr.log')
$taskIis = Start-Process -FilePath (Join-Path ${env:ProgramFiles} 'IIS Express\iisexpress.exe') -ArgumentList @(('/config:' + $taskConfigPath),'/site:VietStarCrmLocal','/systray:false') `
    -WorkingDirectory (Join-Path $taskRoot 'VS_LOAN.Core.Web') -WindowStyle Hidden -PassThru
[ordered]@{ CrmProcessId=$taskIis.Id; GatewayProcessId=$taskGateway.Id; CertificateThumbprint=$taskCert.Thumbprint; CrmBackend='http://localhost:5056/'; SFinanceEntry='http://localhost:5055/sfinance/login?returnUrl=%2Flist-all'; CrmHttps='https://localhost:5443/sfinance'; GatewayOrigin='https://sfinance-gateway.localhost:5444/'; Scope='User-approved shared-origin loopback Development only' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskState 'state.json') -Encoding UTF8
for ($taskAttempt=0; $taskAttempt -lt 10; $taskAttempt++) {
    Start-Sleep -Milliseconds 500
    if ($taskGateway.HasExited -or $taskIis.HasExited) { throw 'A local development process exited. Inspect .verification/sfinance-local and restart the ordinary CRM if needed.' }
    if (Get-NetTCPConnection -LocalPort 5444 -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -eq $taskGateway.Id }) { break }
    if ($taskAttempt -eq 9) { throw 'The HTTPS gateway did not start listening.' }
}
Write-Output 'Started local HTTPS CRM and SFinance compatibility pilot. Production was not modified.'
