#Requires -RunAsAdministrator

param(
    [Parameter(Mandatory = $true)]
    [string]$PublishPath
)

$ErrorActionPreference = "Stop"

$ServiceName = "CaritNetworkMonitor"
$DisplayName = "Carit Network Monitor"

$InstallPath = Join-Path $env:ProgramFiles "Carit\NetworkMonitor"

$DataRoot = Join-Path $env:ProgramData "Carit\NetworkMonitor"

$DataPath = Join-Path $DataRoot "Data"
$LogPath = Join-Path $DataRoot "Logs"

$ExePath = Join-Path $InstallPath "CaritNetworkMonitor.exe"
$ConfigPath = Join-Path $DataRoot "appsettings.json"

function Write-Status {
    param([string]$Message)

    Write-Host "[INFO] $Message" -ForegroundColor Cyan
}

function Invoke-Checked {
    param(
        [string]$File,
        [string[]]$Arguments
    )

    & $File @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "$File fehlgeschlagen: Exitcode $LASTEXITCODE"
    }
}

Clear-Host

Write-Host "====================================================" -ForegroundColor Cyan
Write-Host "        CARIT NETWORK MONITOR - INSTALLATION" -ForegroundColor Cyan
Write-Host "====================================================" -ForegroundColor Cyan

# Vorhandenen Dienst überprüfen
$ExistingService = Get-Service `
    -Name $ServiceName `
    -ErrorAction SilentlyContinue

if ($ExistingService) {
    throw "Der Dienst ist bereits installiert."
}

# Installationsdateien überprüfen
$PublishPath = (Resolve-Path $PublishPath).Path

if (-not (Test-Path (Join-Path $PublishPath "CaritNetworkMonitor.exe"))) {
    throw "Die Programmdatei wurde nicht gefunden."
}

if (-not (Test-Path $ConfigPath)) {
    if (-not (Test-Path (Join-Path $PublishPath "appsettings.json"))) {
        throw "Die Konfigurationsdatei wurde nicht gefunden."
    }
}

# Verzeichnisse erstellen
Write-Status "Erstelle Installationsverzeichnisse..."

New-Item -ItemType Directory -Force `
    -Path $InstallPath, $DataRoot, $DataPath, $LogPath |
    Out-Null

# Datenverzeichnis absichern
Write-Status "Konfiguriere Zugriffsberechtigungen..."

Invoke-Checked "icacls.exe" @(
    $DataRoot,
    "/inheritance:r",
    "/grant:r",
    "*S-1-5-32-544:(OI)(CI)F",
    "*S-1-5-18:(OI)(CI)F",
    "*S-1-5-19:(OI)(CI)RX"
)

foreach ($Path in @($DataPath, $LogPath)) {
    Invoke-Checked "icacls.exe" @(
        $Path,
        "/grant:r",
        "*S-1-5-19:(OI)(CI)M"
    )
}

# Programmdateien kopieren
Write-Status "Kopiere Programmdateien..."

Copy-Item `
    -Path (Join-Path $PublishPath "*") `
    -Destination $InstallPath `
    -Recurse `
    -Force

# Konfiguration nur bei Erstinstallation kopieren
if (-not (Test-Path $ConfigPath)) {

    Write-Status "Erstelle Konfigurationsdatei..."

    Copy-Item `
        -Path (Join-Path $PublishPath "appsettings.json") `
        -Destination $ConfigPath

} else {

    Write-Host "Bestehende Konfiguration bleibt erhalten." `
        -ForegroundColor Yellow
}

# Dienst registrieren
Write-Status "Registriere Windows-Dienst..."

New-Service `
    -Name $ServiceName `
    -DisplayName $DisplayName `
    -BinaryPathName ('"' + $ExePath + '"') `
    -Description "Netzwerk- und Internetüberwachung der Carit GmbH" `
    -StartupType Manual |
    Out-Null

# Eingeschränktes Dienstkonto konfigurieren
Write-Status "Konfiguriere Dienstkonto LocalService..."

Invoke-Checked "sc.exe" @(
    "config",
    $ServiceName,
    "obj=",
    "NT AUTHORITY\LocalService"
)

# Verzögerten automatischen Start einrichten
Invoke-Checked "sc.exe" @(
    "config",
    $ServiceName,
    "start=",
    "delayed-auto"
)

# Wiederherstellungsoptionen konfigurieren
Write-Status "Konfiguriere automatischen Dienstneustart..."

Invoke-Checked "sc.exe" @(
    "failure",
    $ServiceName,
    "reset=",
    "86400",
    "actions=",
    "restart/5000/restart/30000/restart/60000"
)

# Dienst starten
Write-Status "Starte Carit Network Monitor..."

Start-Service -Name $ServiceName

Start-Sleep -Seconds 3

$Service = Get-Service -Name $ServiceName

if ($Service.Status -ne "Running") {
    throw "Der Dienst läuft nicht. Bitte Protokolle prüfen."
}

Write-Host ""
Write-Host "====================================================" -ForegroundColor Green
Write-Host "        INSTALLATION ERFOLGREICH" -ForegroundColor Green
Write-Host "====================================================" -ForegroundColor Green

Write-Host "Dienst:         $ServiceName"
Write-Host "Status:         $($Service.Status)"
Write-Host "Installation:   $InstallPath"
Write-Host "Konfiguration:  $ConfigPath"
Write-Host "Datenbank:      $DataPath"
Write-Host "Protokolle:     $LogPath"