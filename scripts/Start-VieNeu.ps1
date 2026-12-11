[CmdletBinding()]
param([string]$Path = (Join-Path $env:LOCALAPPDATA 'VieNeu-TTS'))

$ErrorActionPreference = 'Stop'
$listener = Get-NetTCPConnection -State Listen -LocalPort 8000 -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $owner = (Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue).ProcessName
    Write-Host "VieNeu đã chạy ở http://127.0.0.1:8000 (cổng 8000 đang do tiến trình $owner, PID $($listener.OwningProcess) giữ). Không chạy thêm bản thứ hai."
    return
}
if (-not (Get-Command uv -ErrorAction SilentlyContinue)) { throw 'Chưa tìm thấy uv. Cài uv theo https://docs.astral.sh/uv/ rồi mở lại PowerShell.' }
if (-not (Test-Path -LiteralPath (Join-Path $Path 'apps\openai_speech.py'))) {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw 'Chưa tìm thấy git. Cài Git for Windows rồi mở lại PowerShell.' }
    if ((Test-Path -LiteralPath $Path) -and (Get-ChildItem -LiteralPath $Path -Force | Select-Object -First 1)) { throw "Thư mục $Path đã có dữ liệu nhưng không phải VieNeu-TTS. Chọn thư mục trống bằng -Path." }
    & git clone https://github.com/pnnbao97/VieNeu-TTS $Path
    if ($LASTEXITCODE -ne 0) { throw 'Tải VieNeu-TTS thất bại. Kiểm tra mạng rồi chạy lại.' }
    Push-Location -LiteralPath $Path
    try {
        & uv sync
        if ($LASTEXITCODE -ne 0) { throw 'uv sync thất bại. Xem thông báo ở trên rồi chạy lại.' }
    }
    finally { Pop-Location }
}

$names = 'VIENEU_BACKEND', 'VIENEU_PRECISION', 'HOST', 'PORT'
$saved = @{}
foreach ($name in $names) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
Push-Location -LiteralPath $Path
try {
    $env:VIENEU_BACKEND = 'onnx'
    $env:VIENEU_PRECISION = 'fp32'
    $env:HOST = '127.0.0.1'
    $env:PORT = '8000'
    Write-Host 'VieNeu-TTS chạy tại http://127.0.0.1:8000 (fp32). Lần chạy đầu tải model vài trăm MB. Nhấn Ctrl+C để dừng.'
    & uv run python -m apps.openai_speech
    if ($LASTEXITCODE -ne 0) { throw 'VieNeu-TTS dừng với lỗi. Xem thông báo ở trên.' }
}
finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    Pop-Location
}
