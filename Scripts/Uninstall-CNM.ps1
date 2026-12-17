#Requires -RunAsAdministrator

$ErrorActionPreference = "Stop"

$ServiceName = "CaritNetworkMonitor"

Clear-Host

Write-Host "============================================" -ForegroundColor Cyan
Write-Host "   CARIT NETWORK MONITOR - DEINSTALLATION" -ForegroundColor Cyan
Write-Host "============================================" -ForegroundColor Cyan

$Service = Get-Service `
    -Name $ServiceName `
    -ErrorAction SilentlyContinue

if (-not $Service) {

    Write-Host "Dienst ist nicht installiert." `
        -ForegroundColor Yellow

    return
}

if ($Service.Status -ne "Stopped") {

    Write-Host "Stoppe Windows-Dienst..."

    Stop-Service -Name $ServiceName

    $Service.WaitForStatus(
        [System.ServiceProcess.ServiceControllerStatus]::Stopped,
        [TimeSpan]::FromSeconds(60)
    )
}

$Service.Dispose()

Write-Host "Entferne Windows-Dienst..."

sc.exe delete $ServiceName

if ($LASTEXITCODE -ne 0) {
    throw "Der Dienst konnte nicht entfernt werden."
}

Write-Host ""
Write-Host "Dienstregistrierung entfernt." `
    -ForegroundColor Green

Write-Host "Programmdateien, Konfiguration und Datenbank bleiben erhalten." `
    -ForegroundColor Yellow