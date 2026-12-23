# Nafas - one local test command (no Colab, no GPU, no Ultralytics needed).
# Run from the repository root:   powershell -ExecutionPolicy Bypass -File .\run-tests.ps1   [-SkipWeb]
#   1. ai-service : the original API tests + the upgrade-pack tests (lesion localization with a real ONNX Runtime)
#   2. ml         : detector dataset preparation + the publish_models <-> model_downloader contract
#   3. web-app    : restore + build of Nafas.sln (skipped with -SkipWeb or when the .NET SDK is missing)
# Prerequisite: .\setup.ps1 has created ai-service\.venv.
param([switch]$SkipWeb)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$py = Join-Path $PSScriptRoot "ai-service\.venv\Scripts\python.exe"
if (-not (Test-Path $py)) { $py = Join-Path $PSScriptRoot "ai-service/.venv/bin/python" }   # PowerShell 7 on Linux/macOS
if (-not (Test-Path $py)) { throw "Run .\setup.ps1 first (ai-service\.venv is missing)." }

$failed = @()
function Step($name, [scriptblock]$body) {
    Write-Host "`n== $name" -ForegroundColor Cyan
    & $body
    if ($LASTEXITCODE -ne 0) { $script:failed += $name; Write-Warning "$name FAILED" }
}

$env:TF_CPP_MIN_LOG_LEVEL = "3"
$env:TF_ENABLE_ONEDNN_OPTS = "0"

Step "ai-service (pytest)" {
    Push-Location ai-service
    try {
        & $py -m pip install -q -r requirements-dev.txt
        & $py -m pytest -q
    } finally { Pop-Location }
}

Step "ml (pytest)" {
    Push-Location ml
    try {
        & $py -m pip install -q pytest pydicom pyyaml
        & $py -m pytest -q
    } finally { Pop-Location }
}

if (-not $SkipWeb) {
    if (Get-Command dotnet -ErrorAction SilentlyContinue) {
        Step "web-app (restore + build)" {
            Push-Location web-app
            try {
                dotnet restore Nafas.sln
                if ($LASTEXITCODE -eq 0) { dotnet build Nafas.sln -c Debug --no-restore }
            } finally { Pop-Location }
        }
    } else {
        Write-Warning "dotnet not found: web-app build skipped (install the .NET 8 SDK)."
    }
}

if ($failed.Count -gt 0) {
    Write-Host "`nFAILED: $($failed -join ', ')" -ForegroundColor Red
    exit 1
}
Write-Host "`nAll checks passed." -ForegroundColor Green
