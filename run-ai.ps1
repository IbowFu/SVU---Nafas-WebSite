# Starts the Python AI service on http://127.0.0.1:8000
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "ai-service")
if (-not (Test-Path ".venv")) { throw "Run .\setup.ps1 first." }
& .\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000
