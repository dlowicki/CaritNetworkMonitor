#Requires -Version 5.1

param(
    [string]$Version = "0.9.2"
)

$ErrorActionPreference = "Stop"

$ProjectRoot = Split-Path -Parent $PSScriptRoot

$ProjectFile = Join-Path `
    $ProjectRoot "CaritNetworkMonitor.csproj"

$Timestamp = Get-Date -Format "yyyyMMdd-HHmmss"

$OutputDirectory = Join-Path `
    (Split-Path -Parent $ProjectRoot) `
    "CNM-Publish-$Version-$Timestamp"

Clear-Host

Write-Host "=========================================="
Write-Host "       CARIT NETWORK MONITOR"
Write-Host "       RELEASE BUILDER"
Write-Host "=========================================="

Write-Host ""
Write-Host "[INFO] Version: $Version" -ForegroundColor Cyan
Write-Host "[INFO] Zielplattform: Windows x64"
Write-Host "[INFO] Erstelle Installationspaket..."
Write-Host ""

dotnet publish $ProjectFile `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    "-p:Version=$Version" `
    -o $OutputDirectory

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish ist fehlgeschlagen."
}

$ExePath = Join-Path `
    $OutputDirectory `
    "CaritNetworkMonitor.exe"

if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "Programmdatei wurde nicht erstellt."
}

$IndexPath = Join-Path $OutputDirectory "wwwroot\index.html"

if (-not (Test-Path -LiteralPath $IndexPath)) {
    throw "Webdashboard fehlt im Installationspaket."
}

Copy-Item `
    -LiteralPath (Join-Path $PSScriptRoot "Install-CNM.ps1") `
    -Destination $OutputDirectory

Copy-Item `
    -LiteralPath (Join-Path $PSScriptRoot "Uninstall-CNM.ps1") `
    -Destination $OutputDirectory

# Keine lokalen Kundenkonfigurationen verteilen.
Get-ChildItem `
    -LiteralPath $OutputDirectory `
    -Filter "appsettings*.json" `
    -File |
    Remove-Item

Set-Content `
    -LiteralPath (Join-Path $OutputDirectory "version.txt") `
    -Value $Version `
    -Encoding UTF8

Write-Host ""
Write-Host "[ OK ] Installationspaket erstellt." `
    -ForegroundColor Green

Write-Host "[INFO] Ausgabeverzeichnis:"
Write-Host $OutputDirectory -ForegroundColor Cyan

Write-Host ""
Write-Host "[INFO] Paketinhalt:"

Get-ChildItem -LiteralPath $OutputDirectory |
    Format-Table Name, Length -AutoSize