using System.Diagnostics;
using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;
using CaritNetworkMonitor.Services;

namespace CaritNetworkMonitor;

public class DiagnosisWorker : MonitorBackgroundService
{
    private readonly MonitoringSnapshotService _snapshots;
    private readonly DiagnosisService _diagnosisService;
    private readonly DatabaseService _database;
    private readonly DiagnosisSettings _settings;

    private string? _candidateCode;
    private DateTime _candidateStarted;

    private readonly Stopwatch _candidateAge = new();

    private long? _activeId;
    private string? _activeCode;
    private DateTime? _activeStart;

    public DiagnosisWorker(
        MonitoringSnapshotService snapshots,
        DiagnosisService diagnosisService,
        DatabaseService database,
        MonitoringSettings settings)
    {
        _snapshots = snapshots;
        _diagnosisService = diagnosisService;
        _database = database;
        _settings = settings.Diagnosis;
    }

protected override async Task RunMonitoringAsync(
    CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            ConsoleHelper.Info(
                "Übergreifende Diagnose deaktiviert.");

            return;
        }

        if (_settings.IntervalSeconds <= 0 ||
            _settings.ConfirmationSeconds < 0)
        {
            ConsoleHelper.Error(
                "Ungültige Diagnose-Konfiguration.");

            return;
        }

        ConsoleHelper.Success(
            "Übergreifende Störungsdiagnose gestartet.");

        ConsoleHelper.Info(
            $"Diagnoseintervall: " +
            $"{_settings.IntervalSeconds} Sekunden");

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(
                _settings.IntervalSeconds));

        try
        {
            do
            {
                if (stoppingToken.IsCancellationRequested)
                    break;

                try
                {
                    var snapshot = _snapshots.Read();

                    var result =
                        _diagnosisService.Evaluate(snapshot);

                    Process(result, DateTime.UtcNow);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error(
                        $"Diagnosefehler: {ex.Message}");
                }

            } while (await timer.WaitForNextTickAsync(
                stoppingToken
            ));
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Reguläre Beendigung
        }
        finally
        {
            if (_activeId.HasValue)
            {
                try
                {
                    var stoppedAt = DateTime.UtcNow;

                    if (_activeStart.HasValue &&
                        stoppedAt < _activeStart.Value)
                    {
                        stoppedAt = _activeStart.Value;
                    }

                    _database.InterruptDiagnosis(
                        _activeId.Value,
                        stoppedAt);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Warning(
                        $"Diagnose konnte nicht " +
                        $"abgeschlossen werden: {ex.Message}");
                }
            }

            ConsoleHelper.Info(
                "Übergreifende Störungsdiagnose beendet.");
        }
    }

    private void Process(
        DiagnosisResult result,
        DateTime now)
    {
        // Zustandsänderung vormerken
        if (_candidateCode != result.Code)
        {
            _candidateCode = result.Code;
            _candidateStarted = now;
            _candidateAge.Restart();
        }

        // Diagnose bereits aktiv
        if (_activeCode == result.Code)
            return;

        // Kurzzeitige Zustandswechsel ignorieren
        if (_candidateAge.Elapsed.TotalSeconds <
            _settings.ConfirmationSeconds)
        {
            return;
        }

        var start = _candidateStarted;

        if (_activeStart.HasValue &&
            start < _activeStart.Value)
        {
            start = _activeStart.Value;
        }

        long id = _database.SwitchDiagnosis(
            _activeId,
            _activeStart,
            result,
            start
        );

        _activeId = id;
        _activeCode = result.Code;
        _activeStart = start;

        string message =
            $"DIAGNOSE | {result.Code} | " +
            $"ID: {id} | {result.Description}";

        if (result.Code == "HEALTHY")
        {
            ConsoleHelper.Success(message);
        }
        else if (result.Code is
            "NETWORK_DOWN" or
            "WAN_DOWN" or
            "DNS_FAILURE" or
            "HTTPS_FAILURE" or
            "TLS_ERROR")
        {
            ConsoleHelper.Error(message);
        }
        else
        {
            ConsoleHelper.Warning(message);
        }
    }
}