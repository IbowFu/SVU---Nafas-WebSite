# Starts the ASP.NET Core site on http://localhost:5000 (HTTPS: https://localhost:5001 with -Https)
param([switch]$Https)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$profileName = if ($Https) { "https" } else { "http" }
dotnet run --project web-app\Nafas.Web --launch-profile $profileName
