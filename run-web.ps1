
param([switch]$Https)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$profileName = if ($Https) { "https" } else { "http" }
dotnet run --project web-app\Nafas.Web --launch-profile $profileName
