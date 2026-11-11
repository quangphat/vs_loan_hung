$ErrorActionPreference = 'Stop'

$appPath = Join-Path $PSScriptRoot 'VS_LOAN.Core.Web'
$iisPath = Join-Path ${env:ProgramFiles} 'IIS Express\iisexpress.exe'
$port = 5055

if (-not (Test-Path -LiteralPath $iisPath)) {
    throw "Không tìm thấy IIS Express tại: $iisPath"
}

if (-not (Test-Path -LiteralPath $appPath)) {
    throw "Không tìm thấy thư mục ứng dụng tại: $appPath"
}

Write-Host "Đang chạy VS_LOAN.Core.Web tại http://localhost:$port/" -ForegroundColor Green
Write-Host "Nhấn Q trong cửa sổ này để dừng IIS Express." -ForegroundColor Yellow

& $iisPath (('/path:' + $appPath)) (('/port:' + $port)) '/clr:v4.0'
