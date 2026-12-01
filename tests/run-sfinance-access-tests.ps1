$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskWebBin=Join-Path $taskRoot 'VS_LOAN.Core.Web\bin'
$taskTestRoot=Join-Path $taskRoot '.verification\sfinance'
New-Item -ItemType Directory -Path $taskTestRoot -Force | Out-Null
$taskFramework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
foreach ($taskDll in @('VS_LOAN.Core.Web.dll','System.Web.Mvc.dll','Newtonsoft.Json.dll','System.Web.Razor.dll','System.Web.WebPages.dll','System.Web.WebPages.Razor.dll')) {
    Copy-Item -LiteralPath (Join-Path $taskWebBin $taskDll) -Destination $taskTestRoot -Force
}
$taskReferences=@('/r:System.Web.dll','/r:System.Core.dll') + @(Get-ChildItem -LiteralPath $taskTestRoot -Filter '*.dll' | ForEach-Object { '/r:'+$_.FullName })
$taskExe=Join-Path $taskTestRoot 'SFinanceAccessTests.exe'
& (Join-Path $taskFramework 'csc.exe') /nologo /target:exe ('/out:'+$taskExe) $taskReferences (Join-Path $PSScriptRoot 'SFinanceAccessTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'SFinance access test compilation failed.' }
& $taskExe $taskRoot
if ($LASTEXITCODE -ne 0) { throw 'SFinance access checks failed.' }
