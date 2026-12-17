#Requires -Version 5.1
#Requires -RunAsAdministrator

[CmdletBinding(
    SupportsShouldProcess = $true,
    ConfirmImpact = "High"
)]

param(
    [switch]$RemoveData,

    [switch]$RemoveDeploymentBackups
)

$ErrorActionPreference = "Stop"

if (-not [Environment]::Is64BitProcess) {
    throw "Bitte eine 64-Bit-PowerShell verwenden."
}

$ServiceName = "CaritNetworkMonitor"

$InstallDir = Join-Path `
    $env:ProgramFiles "Carit\NetworkMonitor"

$DataRoot = Join-Path `
    $env:ProgramData "Carit\NetworkMonitor"

$ExePath = Join-Path `
    $InstallDir "CaritNetworkMonitor.exe"

$InstallParent = Split-Path -Parent $InstallDir

function Write-Step {

    param([string]$Message)

    Write-Host "[INFO] $Message" -ForegroundColor Cyan
}

function Write-Success {

    param([string]$Message)

    Write-Host "[ OK ] $Message" -ForegroundColor Green
}

function Write-Warn {

    param([string]$Message)

    Write-Host "[WARN] $Message" -ForegroundColor Yellow
}

function Get-CnmService {

    Get-CimInstance `
        -ClassName Win32_Service `
        -Filter "Name='$ServiceName'"
}

function Assert-SafeDirectory {

    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    $Root = Get-Item -LiteralPath $Path -Force

    if (-not $Root.PSIsContainer) {
        throw "Kein gueltiges Verzeichnis: $Path"
    }

    # Verzeichnispfad und uebergeordnete Ordner pruefen.
    $Current = $Root

    while ($null -ne $Current) {

        if (
            $Current.Attributes -band
            [System.IO.FileAttributes]::ReparsePoint
        ) {
            throw "Verknuepfter Verzeichnispfad erkannt: $($Current.FullName)"
        }

        $Current = $Current.Parent
    }

    # Keine symbolischen Links oder Junctions
    # innerhalb des zu loeschenden Verzeichnisses zulassen.
    $Directories = New-Object `
        'System.Collections.Generic.Stack[string]'

    $Directories.Push($Root.FullName)

    while ($Directories.Count -gt 0) {

        $Directory = $Directories.Pop()

        foreach ($Item in (
            Get-ChildItem -LiteralPath $Directory -Force
        )) {

            if (
                $Item.Attributes -band
                [System.IO.FileAttributes]::ReparsePoint
            ) {
                throw "Verknuepfter Dateipfad erkannt: $($Item.FullName)"
            }

            if ($Item.PSIsContainer) {
                $Directories.Push($Item.FullName)
            }
        }
    }
}

function Remove-CnmDirectory {

    param([string]$Path)

    if (Test-Path -LiteralPath $Path) {

        Assert-SafeDirectory $Path

        Remove-Item `
            -LiteralPath $Path `
            -Recurse `
            -Force `
            -Confirm:$false `
            -ErrorAction Stop

        Write-Success "Verzeichnis entfernt: $Path"
    }
}

Clear-Host

Write-Host "=========================================="
Write-Host "       CARIT NETWORK MONITOR"
Write-Host "             UNINSTALLER"
Write-Host "=========================================="
Write-Host ""

Write-Step "Dienst: $ServiceName"
Write-Step "Programmverzeichnis: $InstallDir"
Write-Step "Datenverzeichnis: $DataRoot"

Write-Host ""

if ($RemoveData) {

    Write-Warn "VOLLSTAENDIGE DEINSTALLATION"
    Write-Warn "Datenbank, Konfiguration, Logs und Datensicherungen werden geloescht."

}
else {

    Write-Step "Kundendaten bleiben erhalten."
}

# ==========================================
# INSTALLATION PRUEFEN
# ==========================================

$ExistingService = Get-CnmService

if ($null -ne $ExistingService) {

    if ($ExistingService.PathName.Trim('"') -ne $ExePath) {

        throw "Der Dienst verwendet einen unerwarteten Programmpfad. Abbruch."
    }

    Write-Success "CNM-Windows-Dienst gefunden."

}
else {

    Write-Warn "CNM-Windows-Dienst nicht vorhanden."
}

if (Test-Path -LiteralPath $InstallDir) {

    if (
        -not (Test-Path -LiteralPath $ExePath) -and
        -not (Test-Path -LiteralPath (
            Join-Path $InstallDir "version.txt"
        ))
    ) {
        throw "Installationsordner kann nicht eindeutig CNM zugeordnet werden."
    }

    Assert-SafeDirectory $InstallDir
}

if ($RemoveData) {
    Assert-SafeDirectory $DataRoot
}

# ==========================================
# ALTE PROGRAMMVERSIONEN ERMITTELN
# ==========================================

$OldDirectories = @()

if (Test-Path -LiteralPath $InstallParent) {

    $OldDirectories = @(
        Get-ChildItem `
            -LiteralPath $InstallParent `
            -Directory `
            -Force |
        Where-Object {
            $_.Name -match `
                '^NetworkMonitor\.(backup|failed|stage)\.[a-fA-F0-9]{32}$'
        }
    )
}

if ($RemoveDeploymentBackups) {

    foreach ($Directory in $OldDirectories) {
        Assert-SafeDirectory $Directory.FullName
    }

    Write-Step "Alte Installationsverzeichnisse: $($OldDirectories.Count)"

}
elseif ($OldDirectories.Count -gt 0) {

    Write-Step "Alte Installationsverzeichnisse bleiben erhalten."
}

# ==========================================
# BESTAETIGUNG / WHATIF
# ==========================================

$Action = "Windows-Dienst und Programmdateien entfernen"

if ($RemoveData) {
    $Action += "; Kundendaten und Datensicherungen loeschen"
}

if ($RemoveDeploymentBackups) {
    $Action += "; alte Installationsverzeichnisse loeschen"
}

if (-not $PSCmdlet.ShouldProcess(
    "$ServiceName | $InstallDir | $DataRoot",
    $Action
)) {
    return
}

try {

    # ======================================
    # WINDOWS-DIENST STOPPEN
    # ======================================

    if ($null -ne $ExistingService) {

        Write-Step "Beende Windows-Dienst."

        $Service = Get-Service -Name $ServiceName

        try {

            if ($Service.Status -ne "Stopped") {

                Stop-Service `
                    -Name $ServiceName `
                    -Confirm:$false

                $Service.WaitForStatus(
                    "Stopped",
                    [TimeSpan]::FromSeconds(60)
                )
            }

        }
        finally {

            $Service.Dispose()
        }

        Write-Success "Windows-Dienst beendet."

        # ==================================
        # WINDOWS-DIENST ENTFERNEN
        # ==================================

        Write-Step "Entferne Windows-Dienst."

        & sc.exe delete $ServiceName

        if ($LASTEXITCODE -ne 0) {

            throw "Windows-Dienst konnte nicht entfernt werden."
        }

        $Deadline = (Get-Date).AddSeconds(30)

        while (
            ($null -ne (Get-CnmService)) -and
            ((Get-Date) -lt $Deadline)
        ) {
            Start-Sleep -Seconds 1
        }

        if ($null -ne (Get-CnmService)) {

            throw "Dienst ist noch zur Loeschung vorgemerkt. Bitte Dienste-Verwaltung schliessen oder Windows neu starten."
        }

        Write-Success "Windows-Dienst entfernt."
    }

    # ======================================
    # PROGRAMMDATEIEN ENTFERNEN
    # ======================================

    Write-Step "Entferne Programmdateien."

    Remove-CnmDirectory $InstallDir

    # ======================================
    # KUNDENDATEN ENTFERNEN ODER BEHALTEN
    # ======================================

    if ($RemoveData) {

        Write-Step "Entferne Kundendaten."

        Remove-CnmDirectory $DataRoot

    }
    else {

        Write-Success "Kundendaten wurden nicht geloescht."
    }

    # ======================================
    # ALTE INSTALLATIONSVERZEICHNISSE
    # ======================================

    if ($RemoveDeploymentBackups) {

        foreach ($Directory in $OldDirectories) {

            Remove-CnmDirectory $Directory.FullName
        }
    }

    # ======================================
    # ABSCHLUSS
    # ======================================

    Write-Host ""
    Write-Host "=========================================="

    Write-Success "CARIT NETWORK MONITOR DEINSTALLIERT"

    Write-Host "=========================================="
    Write-Host ""

    if (-not $RemoveData) {

        Write-Host "Kundendaten befinden sich weiterhin unter:"
        Write-Host $DataRoot -ForegroundColor Cyan
    }

    if (
        -not $RemoveDeploymentBackups -and
        $OldDirectories.Count -gt 0
    ) {

        Write-Host ""
        Write-Host "Alte Installationsverzeichnisse wurden behalten:"

        $OldDirectories |
            Select-Object Name, FullName |
            Format-Table -AutoSize
    }

}
catch {

    Write-Host ""
    Write-Host "[FEHLER] $($_.Exception.Message)" `
        -ForegroundColor Red

    Write-Warn "Deinstallation nicht vollstaendig abgeschlossen."

    throw
}