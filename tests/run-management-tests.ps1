param([switch]$WithDatabase)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path $PSScriptRoot -Parent
$taskTestRoot = Join-Path $taskRoot '.verification\management'
$taskBin = Join-Path $taskTestRoot 'bin'
New-Item -ItemType Directory -Path $taskBin -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $taskRoot 'VS_LOAN.Core.Web\bin\XMLConnect') -Destination $taskBin -Recurse -Force
Copy-Item -LiteralPath (Join-Path $taskRoot 'VS_LOAN.Core.Web\bin\App_Data') -Destination $taskBin -Recurse -Force
Get-ChildItem -LiteralPath (Join-Path $taskRoot 'VS_LOAN.Core.Web\bin') -Filter '*.dll' | Copy-Item -Destination $taskBin -Force
[xml]$taskConfig = Get-Content -LiteralPath (Join-Path $taskBin 'XMLConnect\LOAN_hibernate.cfg.xml')
$taskDatabase = 'VSLoanManagementTest_' + [guid]::NewGuid().ToString('N')
$taskConnectionString = 'Server=localhost;Database=' + $taskDatabase + ';Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5'
($taskConfig.SelectNodes('//*[local-name()="property"]') | Where-Object { $_.name -eq 'connection.connection_string' }).InnerText = $taskConnectionString
$taskConfig.Save((Join-Path $taskBin 'XMLConnect\LOAN_hibernate.cfg.xml'))
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$taskFramework = Split-Path $taskCompiler -Parent
$taskReferences = @(Get-ChildItem -LiteralPath $taskBin -Filter '*.dll' | Where-Object { -not (Test-Path -LiteralPath (Join-Path $taskFramework $_.Name)) } | ForEach-Object { try { [Reflection.AssemblyName]::GetAssemblyName($_.FullName) | Out-Null; '/r:' + $_.FullName } catch {} })
$taskArguments = @('/nologo','/target:exe',('/out:' + (Join-Path $taskTestRoot 'ManagementRegressionTests.exe')),'/r:System.IO.Compression.dll','/r:System.Xml.Linq.dll','/r:System.Web.dll','/r:System.Net.Http.dll','/r:Microsoft.CSharp.dll') + $taskReferences + (Join-Path $PSScriptRoot 'ManagementRegressionTests.cs')
& $taskCompiler $taskArguments
if ($LASTEXITCODE -ne 0) { throw 'Test harness compilation failed.' }

function Invoke-TestSql([string]$connectionString,[string]$sql) {
    $connection = New-Object System.Data.SqlClient.SqlConnection $connectionString
    try {
        $connection.Open()
        foreach ($batch in [regex]::Split($sql,'(?im)^\s*GO\s*;?\s*$')) {
            if (-not [string]::IsNullOrWhiteSpace($batch)) { $command = $connection.CreateCommand(); $command.CommandText=$batch; $command.CommandTimeout=120; [void]$command.ExecuteNonQuery() }
        }
    } finally { $connection.Dispose() }
}

$taskMaster = 'Server=localhost;Database=master;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5'
$taskCreated = $false
try {
    if ($WithDatabase) {
        Invoke-TestSql $taskMaster ('CREATE DATABASE [' + $taskDatabase + ']')
        $taskCreated = $true
        Invoke-TestSql $taskConnectionString (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'management_fixture.sql') -Raw -Encoding UTF8)
        $taskLegacyRoles = Get-Content -LiteralPath (Join-Path $taskRoot 'role_three_levels.sql') -Raw -Encoding UTF8
        $taskUpdateIndex = $taskLegacyRoles.IndexOf('CREATE OR ALTER PROCEDURE dbo.sp_Employee_UpdateUser_v2')
        Invoke-TestSql $taskConnectionString $taskLegacyRoles.Substring($taskUpdateIndex)
        foreach ($taskScript in @('sql\employee_management.sql','sql\employee_management.sql','sql\shb_finance_lead.sql','sql\shb_finance_lead.sql','tests\management_seed.sql')) {
            Invoke-TestSql $taskConnectionString (Get-Content -LiteralPath (Join-Path $taskRoot $taskScript) -Raw -Encoding UTF8)
        }
    }
    Push-Location $taskTestRoot
    try {
        if ($WithDatabase) { & '.\ManagementRegressionTests.exe' $taskRoot $taskDatabase }
        else { & '.\ManagementRegressionTests.exe' $taskRoot }
        if ($LASTEXITCODE -ne 0) { throw 'Management regression tests failed.' }
    } finally { Pop-Location }
} finally {
    if ($taskCreated -and $taskDatabase -match '^VSLoanManagementTest_[a-f0-9]{32}$') {
        Invoke-TestSql $taskMaster ('ALTER DATABASE [' + $taskDatabase + '] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [' + $taskDatabase + ']')
    }
}
