# Opens two PowerShell windows: the AI service and the web app.
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Start-Process powershell -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-File", "`"$root\run-ai.ps1`""
Start-Sleep -Seconds 3
Start-Process powershell -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-File", "`"$root\run-web.ps1`""
Write-Host "AI service: http://127.0.0.1:8000/docs   |   Site: http://localhost:5000" -ForegroundColor Green
Write-Host "Development admin: admin@nafas.local / Nafas#Admin2026  (change before any real use)"
