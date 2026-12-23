# Nafas - one-time setup (Windows PowerShell 5.1+ or PowerShell 7).
# Run from the repository root:   powershell -ExecutionPolicy Bypass -File .\setup.ps1
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

function Need($cmd, $hint) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "'$cmd' was not found. $hint" }
}

Write-Host "== Checking prerequisites" -ForegroundColor Cyan
Need dotnet ".NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0"
Need py     "Python 3.11 (with the 'py' launcher): https://www.python.org/downloads/"
$dotnetVersion = (dotnet --version)
if (-not $dotnetVersion.StartsWith("8.")) { Write-Warning ".NET SDK $dotnetVersion found; this project targets 8.x (global.json is not enforced)." }
py -3.11 --version

Write-Host "== AI service (Python venv + dependencies; TensorFlow is a large download)" -ForegroundColor Cyan
Push-Location ai-service
if (-not (Test-Path ".venv")) { py -3.11 -m venv .venv }
& .\.venv\Scripts\python.exe -m pip install --upgrade pip
& .\.venv\Scripts\python.exe -m pip install -r requirements.txt
if (-not (Test-Path ".env")) { Copy-Item ".env.example" ".env" }
Pop-Location

Write-Host "== Web app (restore + build)" -ForegroundColor Cyan
Push-Location web-app
dotnet restore Nafas.sln
dotnet build Nafas.sln -c Debug --no-restore
Pop-Location

Write-Host "== Trusting the local HTTPS development certificate (optional, asks for confirmation)" -ForegroundColor Cyan
try { dotnet dev-certs https --trust } catch { Write-Warning "Skipped: $($_.Exception.Message)" }

if (-not (Test-Path "ml\artifacts\nafas_model.keras")) {
    Write-Warning "No trained model found at ml\artifacts\nafas_model.keras."
    Write-Warning "Train it first (Colab notebook or WSL2 GPU, see ml\README.md) and copy the 'artifacts' folder to ml\artifacts."
    Write-Warning "Until then the site runs, but analysis reports 'service unavailable'."
}
Write-Host "`nDone. Start everything with:  .\run-all.ps1" -ForegroundColor Green
