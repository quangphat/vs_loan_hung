param([switch]$RemoveLocalHttpsSetup)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$taskStateRoot = Join-Path $taskRoot '.verification\sfinance-local'
$taskState = Get-Content -LiteralPath (Join-Path $taskStateRoot 'state.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($taskId in @($taskState.CrmProcessId,$taskState.GatewayProcessId)) {
    $taskProcess = Get-CimInstance Win32_Process -Filter ('ProcessId=' + [int]$taskId)
    if ($taskProcess -and ($taskProcess.CommandLine.Contains((Join-Path $taskStateRoot 'applicationhost.config')) -or
        $taskProcess.CommandLine.Contains((Join-Path $taskRoot 'SFinance.Gateway\bin\Release\net10.0\SFinance.Gateway.dll')))) {
        Stop-Process -Id $taskProcess.ProcessId
    }
}
if ($RemoveLocalHttpsSetup) {
    $taskBinding = & netsh http show sslcert ipport=127.0.0.1:5443
    if (($taskBinding -join ' ') -match $taskState.CertificateThumbprint) {
        & netsh http delete sslcert ipport=127.0.0.1:5443 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not remove the task-owned local SSL binding.' }
    }
    $taskHostsPath = Join-Path $env:WINDIR 'System32\drivers\etc\hosts'
    $taskHosts = [IO.File]::ReadAllText($taskHostsPath)
    $taskHosts = [regex]::Replace($taskHosts,'(?m)^127\.0\.0\.1 sfinance-gateway\.localhost # VietStar SFinance local development\r?\n?','')
    [IO.File]::WriteAllText($taskHostsPath,$taskHosts,(New-Object Text.UTF8Encoding $false))
    $taskCertPath = 'Cert:\LocalMachine\My\' + $taskState.CertificateThumbprint
    if (Test-Path -LiteralPath $taskCertPath) {
        $taskCert = Get-Item -LiteralPath $taskCertPath
        if ($taskCert.FriendlyName -eq 'VietStar SFinance local development') {
            Remove-Item -LiteralPath $taskCertPath
            $taskTrustPath = 'Cert:\CurrentUser\Root\' + $taskState.CertificateThumbprint
            if (Test-Path -LiteralPath $taskTrustPath) { Remove-Item -LiteralPath $taskTrustPath }
        }
    }
}
$env:SFINANCE_ENVIRONMENT = 'Production'
Start-Process -FilePath (Join-Path ${env:ProgramFiles} 'IIS Express\iisexpress.exe') -ArgumentList @(('/path:' + (Join-Path $taskRoot 'VS_LOAN.Core.Web')),'/port:5055','/clr:v4.0') `
    -WorkingDirectory (Join-Path $taskRoot 'VS_LOAN.Core.Web') -WindowStyle Hidden | Out-Null
Write-Output 'Stopped the local SFinance pilot and restored the ordinary CRM at http://localhost:5055. Production IIS was not modified.'
