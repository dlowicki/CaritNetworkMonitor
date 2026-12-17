#Requires -Version 5.1
#Requires -RunAsAdministrator

param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Install", "Update")]
    [string]$Mode,

    [string]$SourceDirectory = $PSScriptRoot,

    [string]$ConfigPath
)

$ErrorActionPreference = "Stop"

if (-not [Environment]::Is64BitProcess) {
    throw "Bitte eine 64-Bit-PowerShell verwenden."
}

$ServiceName = "CaritNetworkMonitor"

$DisplayName = "Carit Network Monitor"

$InstallDir = Join-Path `
    $env:ProgramFiles "Carit\NetworkMonitor"

$DataRoot = Join-Path `
    $env:ProgramData "Carit\NetworkMonitor"

$DataDir = Join-Path $DataRoot "Data"

$LogDir = Join-Path $DataRoot "Logs"

$ConfigFile = Join-Path $DataRoot "appsettings.json"

$ExePath = Join-Path $InstallDir "CaritNetworkMonitor.exe"

$DeploymentId = [Guid]::NewGuid().ToString("N")

$StageDir = "$InstallDir.stage.$DeploymentId"

$BackupDir = "$InstallDir.backup.$DeploymentId"

$FailedDir = "$InstallDir.failed.$DeploymentId"

$OldMoved = $false
$NewMoved = $false
$ServiceCreated = $false
$WasRunning = $false

function Write-Step {

    param([string]$Message)

    Write-Host "[INFO] $Message" -ForegroundColor Cyan
}

function Write-Success {

    param([string]$Message)

    Write-Host "[ OK ] $Message" -ForegroundColor Green
}

function Invoke-Checked {

    param(
        [string]$Executable,
        [string[]]$Arguments
    )

    & $Executable @Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "$Executable meldet Fehlercode $LASTEXITCODE."
    }
}

function Set-PrivateDirectory {

    param([string]$Path)

    Invoke-Checked "icacls.exe" @(
        $Path,
        "/grant:r",
        "*S-1-5-18:(OI)(CI)F",
        "*S-1-5-32-544:(OI)(CI)F"
    )

    Invoke-Checked "icacls.exe" @(
        $Path,
        "/inheritance:r"
    )
}

function Stop-CnmService {

    $Service = Get-Service `
        -Name $ServiceName `
        -ErrorAction SilentlyContinue

    if ($null -ne $Service) {

        if ($Service.Status -ne "Stopped") {

            Stop-Service `
                -Name $ServiceName `
                -ErrorAction Stop

            $Service.WaitForStatus(
                "Stopped",
                [TimeSpan]::FromSeconds(60)
            )
        }

        $Service.Dispose()
    }
}

function Test-CnmHealth {

    param([int]$Port)

    $Deadline = (Get-Date).AddSeconds(90)

    while ((Get-Date) -lt $Deadline) {

        try {

            $Service = Get-CimInstance `
                -ClassName Win32_Service `
                -Filter "Name='$ServiceName'"

            if ($Service.State -eq "Running") {

                $Listeners = Get-NetTCPConnection `
                    -LocalPort $Port `
                    -State Listen `
                    -ErrorAction SilentlyContinue |
                    Where-Object {
                        $_.OwningProcess -eq $Service.ProcessId
                    }

                if ($Listeners) {

                    $Runtime = Invoke-RestMethod `
                        -Uri "http://127.0.0.1:$Port/api/runtime" `
                        -TimeoutSec 3 `
                        -UseBasicParsing

                    if ($Runtime.isWindowsService -eq $true) {

                        $Overview = Invoke-RestMethod `
                            -Uri "http://127.0.0.1:$Port/api/overview" `
                            -TimeoutSec 5 `
                            -UseBasicParsing

                        if ($null -ne $Overview.application) {
                            return
                        }
                    }
                }
            }

        } catch {
            # Der Dienst benötigt möglicherweise noch Zeit.
        }

        Start-Sleep -Seconds 2
    }

    throw "Der Dienst oder das Webdashboard ist nicht erreichbar."
}

Clear-Host

Write-Host "=========================================="
Write-Host "       CARIT NETWORK MONITOR"
Write-Host "       INSTALLER / UPDATER"
Write-Host "=========================================="
Write-Host ""

Write-Step "Modus: $Mode"

# ==========================================
# INSTALLATIONSPAKET PRÜFEN
# ==========================================

$SourceDirectory = (
    Resolve-Path -LiteralPath $SourceDirectory
).Path

$SourceExe = Join-Path `
    $SourceDirectory "CaritNetworkMonitor.exe"

$SourceIndex = Join-Path `
    $SourceDirectory "wwwroot\index.html"

if (-not (Test-Path -LiteralPath $SourceExe -PathType Leaf)) {
    throw "CaritNetworkMonitor.exe fehlt im Paket."
}

if (-not (Test-Path -LiteralPath $SourceIndex -PathType Leaf)) {
    throw "Das Webdashboard fehlt im Paket."
}

if (
    $SourceDirectory -eq $InstallDir -or
    $SourceDirectory.StartsWith(
        "$InstallDir\",
        [StringComparison]::OrdinalIgnoreCase
    )
) {
    throw "Das Paket darf nicht im Installationsordner liegen."
}

$ExistingService = Get-CimInstance `
    -ClassName Win32_Service `
    -Filter "Name='$ServiceName'"

if ($Mode -eq "Install") {

    if ($null -ne $ExistingService) {
        throw "Der Dienst existiert bereits. Update-Modus verwenden."
    }

    if (Test-Path -LiteralPath $InstallDir) {
        throw "Installationsordner existiert bereits. Bitte prüfen."
    }

    if (Test-Path -LiteralPath $ConfigFile) {

        if ($ConfigPath) {
            throw "Kundenkonfiguration existiert bereits. ConfigPath weglassen, um diese wiederzuverwenden."
        }

        Write-Step "Vorhandene Kundenkonfiguration wird wiederverwendet."

        $Config = Get-Content `
            -LiteralPath $ConfigFile `
            -Raw |
            ConvertFrom-Json

    }
    else {

        if (-not $ConfigPath) {

            throw "Bei einer Neuinstallation ist ConfigPath erforderlich."
        }

        $ConfigPath = (
            Resolve-Path -LiteralPath $ConfigPath
        ).Path

        $Config = Get-Content `
            -LiteralPath $ConfigPath `
            -Raw |
            ConvertFrom-Json
    }
}
else {

    if ($null -eq $ExistingService) {
        throw "Der zu aktualisierende Dienst existiert nicht."
    }

    if (-not (Test-Path -LiteralPath $ConfigFile)) {
        throw "Bestehende Kundenkonfiguration fehlt."
    }

    if (-not (Test-Path -LiteralPath $ExePath)) {
        throw "Bestehende Programmdatei fehlt."
    }

    if ($ConfigPath) {
        throw "Beim Update darf keine neue Konfiguration angegeben werden."
    }

    if ($ExistingService.PathName.Trim('"') -ne $ExePath) {
        throw "Der vorhandene Dienst verwendet einen anderen Programmpfad."
    }

    if ($ExistingService.StartName -notin @(
        "NT AUTHORITY\LocalService",
        "NT AUTHORITY\LOCAL SERVICE"
    )) {
        throw "Der vorhandene Dienst verwendet ein anderes Dienstkonto."
    }

    if ($ExistingService.StartMode -eq "Disabled") {
        throw "Der vorhandene Dienst ist deaktiviert."
    }

    if ($ExistingService.State -notin @(
        "Running",
        "Stopped"
    )) {
        throw "Der vorhandene Dienst befindet sich in einem Übergangszustand."
    }

    $WasRunning = $ExistingService.State -eq "Running"

    $Config = Get-Content `
        -LiteralPath $ConfigFile `
        -Raw |
        ConvertFrom-Json
}

$DashboardPort = 8765

if ($null -ne $Config.Dashboard.Port) {
    $DashboardPort = [int]$Config.Dashboard.Port
}

if ($DashboardPort -lt 1 -or $DashboardPort -gt 65535) {
    throw "Ungültiger Dashboard-Port."
}

Write-Success "Installationspaket und Konfiguration geprüft."

try {

    # ==========================================
    # VERZEICHNISSE UND BERECHTIGUNGEN
    # ==========================================

    Write-Step "Erstelle Verzeichnisse."

    if (-not (Test-Path -LiteralPath $DataRoot)) {

        New-Item `
            -ItemType Directory `
            -Path $DataRoot `
            -Force |
            Out-Null

        Set-PrivateDirectory $DataRoot
    }

    New-Item `
        -ItemType Directory `
        -Path $DataDir, $LogDir `
        -Force |
        Out-Null

    Invoke-Checked "icacls.exe" @(
        $DataRoot,
        "/grant:r",
        "*S-1-5-19:(RX)"
    )

    foreach ($Directory in @($DataDir, $LogDir)) {

        Invoke-Checked "icacls.exe" @(
            $Directory,
            "/grant:r",
            "*S-1-5-19:(OI)(CI)M"
        )
    }

    if (
        $Mode -eq "Install" -and
        -not (Test-Path -LiteralPath $ConfigFile)
    ) {

        Copy-Item `
            -LiteralPath $ConfigPath `
            -Destination $ConfigFile
    }

    Invoke-Checked "icacls.exe" @(
        $ConfigFile,
        "/grant:r",
        "*S-1-5-19:(R)"
    )

    Write-Success "Verzeichnisse und Berechtigungen eingerichtet."

    # ==========================================
    # PROGRAMMDATEIEN VORBEREITEN
    # ==========================================

    Write-Step "Bereite Programmdateien vor."

    New-Item `
        -ItemType Directory `
        -Path $StageDir `
        -Force |
        Out-Null

    Get-ChildItem `
        -LiteralPath $SourceDirectory `
        -Force |

        Where-Object {

            $_.Name -notin @(
                "Data",
                "Logs",
                "Backups",
                "Install-CNM.ps1"
            ) -and

            $_.Name -notlike "appsettings*.json" -and

            $_.Name -notlike "*.db*" -and

            $_.Name -notlike "*.sqlite*"

        } |

        ForEach-Object {

            Copy-Item `
                -LiteralPath $_.FullName `
                -Destination $StageDir `
                -Recurse `
                -Force
        }

    Write-Success "Programmdateien vorbereitet."

    # ==========================================
    # BACKUP BEI UPDATE
    # ==========================================

    if ($Mode -eq "Update") {

        Write-Step "Beende vorhandenen Windows-Dienst."

        Stop-CnmService

        Write-Success "Windows-Dienst beendet."

        $DataBackup = Join-Path `
            $DataRoot "Backups\$DeploymentId"

        Write-Step "Sichere Datenbank und Konfiguration."

        New-Item `
            -ItemType Directory `
            -Path $DataBackup `
            -Force |
            Out-Null

        Set-PrivateDirectory $DataBackup

        Copy-Item `
            -LiteralPath $ConfigFile `
            -Destination $DataBackup

        Copy-Item `
            -LiteralPath $DataDir `
            -Destination $DataBackup `
            -Recurse

        Write-Success "Datensicherung erstellt: $DataBackup"

        Move-Item `
            -LiteralPath $InstallDir `
            -Destination $BackupDir

        $OldMoved = $true

        Write-Success "Vorherige Programmversion gesichert."
    }

    # ==========================================
    # PROGRAMMDATEIEN INSTALLIEREN
    # ==========================================

    Move-Item `
        -LiteralPath $StageDir `
        -Destination $InstallDir

    $NewMoved = $true

    Write-Success "Neue Programmdateien installiert."

    # ==========================================
    # WINDOWS-DIENST ERSTELLEN
    # ==========================================

    if ($Mode -eq "Install") {

        Write-Step "Erstelle Windows-Dienst."

        $Result = Invoke-CimMethod `
            -ClassName Win32_Service `
            -MethodName Create `
            -Arguments @{

                Name = $ServiceName

                DisplayName = $DisplayName

                PathName = ('"{0}"' -f $ExePath)

                ServiceType = [byte]16

                ErrorControl = [byte]1

                StartMode = "Automatic"

                DesktopInteract = $false

                StartName = "NT AUTHORITY\LocalService"
            }

        if ($Result.ReturnValue -ne 0) {
            throw "Diensterstellung fehlgeschlagen: $($Result.ReturnValue)"
        }

        $ServiceCreated = $true

        Invoke-Checked "sc.exe" @(
            "config",
            $ServiceName,
            "start=",
            "delayed-auto"
        )

        Invoke-Checked "sc.exe" @(
            "description",
            $ServiceName,
            "Carit Netzwerküberwachung und Fehlerdiagnose"
        )

        Invoke-Checked "sc.exe" @(
            "failure",
            $ServiceName,
            "reset=",
            "86400",
            "actions=",
            "restart/60000/restart/60000/restart/60000"
        )

        Write-Success "Windows-Dienst eingerichtet."
    }

    # ==========================================
    # DIENST STARTEN UND PRÜFEN
    # ==========================================

    Write-Step "Starte Windows-Dienst."

    Start-Service -Name $ServiceName

    Write-Step "Überprüfe Dienst und Webdashboard."

    Test-CnmHealth -Port $DashboardPort

    Write-Host ""
    Write-Host "=========================================="

    Write-Success "Vorgang erfolgreich abgeschlossen."

    Write-Host ""
    Write-Host "Dienst:       $ServiceName"
    Write-Host "Installation: $InstallDir"
    Write-Host "Konfiguration: $ConfigFile"
    Write-Host "Datenbank:    $DataDir"
    Write-Host "Logs:         $LogDir"
    Write-Host "Dashboard:    http://localhost:$DashboardPort"
    Write-Host ""
    Write-Host "=========================================="
}
catch {

    $OriginalError = $_

    Write-Host ""
    Write-Host "[FEHLER] $($_.Exception.Message)" `
        -ForegroundColor Red

    Write-Step "Versuche vorherigen Zustand wiederherzustellen."

    try {

        if ($NewMoved -or $ServiceCreated) {
            Stop-CnmService
        }

        if ($ServiceCreated) {

            Invoke-Checked "sc.exe" @(
                "delete",
                $ServiceName
            )
        }

        if (
            $NewMoved -and
            (Test-Path -LiteralPath $InstallDir)
        ) {

            Move-Item `
                -LiteralPath $InstallDir `
                -Destination $FailedDir

            Write-Step "Fehlerhafte Version gesichert: $FailedDir"
        }

        if ($OldMoved) {

            Move-Item `
                -LiteralPath $BackupDir `
                -Destination $InstallDir

            Write-Success "Vorherige Programmversion wiederhergestellt."
        }

        if ($Mode -eq "Update" -and $WasRunning) {

            Start-Service -Name $ServiceName

            Test-CnmHealth -Port $DashboardPort

            Write-Success "Vorheriger Dienst wieder erreichbar."
        }

    } catch {

        Write-Warning "Automatische Wiederherstellung nicht vollständig möglich."

        Write-Warning $_.Exception.Message

        Write-Warning "Bitte Installations- und Sicherungsordner manuell prüfen."
    }

    throw $OriginalError
}