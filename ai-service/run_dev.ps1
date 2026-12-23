# Nafas AI service - Windows dev runner (PowerShell). Run from the ai-service folder.
$ErrorActionPreference = "Stop"
if (-not (Test-Path ".venv")) { py -3.11 -m venv .venv }
.\.venv\Scripts\Activate.ps1
python -m pip install --upgrade pip
pip install -r requirements.txt
if (-not (Test-Path ".env")) { Copy-Item ".env.example" ".env" }
uvicorn app.main:app --host 127.0.0.1 --port 8000
