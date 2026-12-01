param([string]$OutputPath,[switch]$PartnerApprovalConfirmed,[switch]$EgressWhitelistConfirmed)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$taskRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $OutputPath) { $OutputPath = Join-Path $taskRoot '.verification\sfinance-connectivity.json' }
$taskConfig = Get-Content -LiteralPath (Join-Path $taskRoot 'VS_LOAN.Core.Web\App_Data\SFinance\appsettings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$taskPartner = [Uri]$taskConfig.SFinance.PartnerLoginUrl
if ($taskPartner.Scheme -ne 'https' -or $taskPartner.UserInfo) { throw 'Only the configured HTTPS partner endpoint may be checked.' }
$taskHandler = New-Object System.Net.Http.HttpClientHandler
$taskHandler.UseCookies = $false
$taskHandler.AllowAutoRedirect = $false
$taskHandler.UseProxy = $false
$taskClient = New-Object System.Net.Http.HttpClient $taskHandler
$taskClient.Timeout = [TimeSpan]::FromSeconds(15)
$taskReport = [ordered]@{ ObservedAtUtc=[DateTimeOffset]::UtcNow.ToString('o'); Scope='Current workspace host; not proof of Production IIS egress'; DirectConnection=$true; CookieStorage=$false; FollowsRedirects=$false }
try {
    try {
        $taskPublicIp = $taskClient.GetStringAsync('https://api.ipify.org').GetAwaiter().GetResult().Trim()
        $taskParsedIp = $null
        if (-not [Net.IPAddress]::TryParse($taskPublicIp,[ref]$taskParsedIp)) { throw 'Invalid egress IP response.' }
        $taskReport.PublicEgressIp = $taskPublicIp
    } catch { $taskReport.EgressCheckError = $_.Exception.GetBaseException().GetType().Name }
    try {
        $taskReport.PartnerDnsAddresses = @([Net.Dns]::GetHostAddresses($taskPartner.DnsSafeHost) | ForEach-Object { $_.ToString() })
        $taskRequest = New-Object System.Net.Http.HttpRequestMessage ([System.Net.Http.HttpMethod]::Get),$taskPartner
        $taskResponse = $taskClient.SendAsync($taskRequest,[System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        try {
            $taskReport.PartnerHttpStatus = [int]$taskResponse.StatusCode
            $taskReport.ValidatedTlsConnection = $true
            $taskReport.ContentType = [string]$taskResponse.Content.Headers.ContentType
            if ($taskResponse.Headers.Contains('CF-Ray')) { $taskReport.PartnerRequestId = @($taskResponse.Headers.GetValues('CF-Ray')) }
            $taskReport.SecurityHeaders = [ordered]@{}
            foreach ($taskHeader in @('Content-Security-Policy','X-Frame-Options','Strict-Transport-Security','Access-Control-Allow-Origin')) {
                if ($taskResponse.Headers.Contains($taskHeader)) { $taskReport.SecurityHeaders[$taskHeader] = @($taskResponse.Headers.GetValues($taskHeader)) }
            }
            if ($taskResponse.Headers.Contains('Set-Cookie')) {
                $taskReport.SetCookieNamesOnly = @($taskResponse.Headers.GetValues('Set-Cookie') | ForEach-Object { ($_ -split '=',2)[0] })
            }
        } finally { $taskResponse.Dispose(); $taskRequest.Dispose() }
    } catch { $taskReport.PartnerCheckError = $_.Exception.GetBaseException().GetType().Name }
    $taskReport.PermissionConfirmed = [bool]$PartnerApprovalConfirmed
    $taskReport.EgressWhitelistConfirmed = [bool]$EgressWhitelistConfirmed
    $taskReport.StartsProxy = $false
    New-Item -ItemType Directory -Path (Split-Path ([IO.Path]::GetFullPath($OutputPath)) -Parent) -Force | Out-Null
    $taskReport | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
    $taskReport | ConvertTo-Json -Depth 5
    if ($taskReport.Contains('EgressCheckError') -or $taskReport.Contains('PartnerCheckError')) { exit 1 }
} finally { $taskClient.Dispose(); $taskHandler.Dispose() }
