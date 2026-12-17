using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;
using CaritNetworkMonitor.Services;

namespace CaritNetworkMonitor;

public class Worker : MonitorBackgroundService
{
    private readonly PingService _pingService;
    private readonly MonitoringSettings _settings;
    private readonly DatabaseService _databaseService;
    private readonly IncidentService _incidentService;
    private readonly QualityService _qualityService;
    private readonly MonitoringSnapshotService _snapshots;
    private readonly System.Diagnostics.Stopwatch _qualityReportTimer =
        System.Diagnostics.Stopwatch.StartNew();

    public Worker(
        PingService pingService,
        MonitoringSettings settings,
        DatabaseService databaseService,
        IncidentService incidentService,
        QualityService qualityService,
        MonitoringSnapshotService snapshots)
    {
        _pingService = pingService;
        _settings = settings;
        _databaseService = databaseService;
        _incidentService = incidentService;
        _qualityService = qualityService;
        _snapshots = snapshots;
    }

    protected override async Task RunMonitoringAsync(
    CancellationToken stoppingToken)
    {
        ConsoleHelper.Success("Netzwerküberwachung gestartet.");
        var targets = _settings.Targets.Where(target => target.Enabled).ToList();

        if (targets.Count == 0)
        {
            ConsoleHelper.Warning("Keine aktiven Überwachungsziele vorhanden.");
            return;
        }

        ConsoleHelper.Info($"Aktive Überwachungsziele: {targets.Count}");
        ConsoleHelper.Info($"Messintervall: {_settings.IntervalSeconds} Sekunde(n)");
        Console.WriteLine();

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.IntervalSeconds));

        try
        {
            do
            {
                var tasks = targets.Select(target =>
                    _pingService.CheckAsync(target, _settings.TimeoutMilliseconds, stoppingToken));
                var results = await Task.WhenAll(tasks);
                _snapshots.PublishPing(results);

                foreach (var result in results)
                    PrintResult(result);

                // Messergebnisse speichern.
                try
                {
                    _databaseService.SaveMeasurements(results);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error($"Datenbankfehler: {ex.Message}");
                }

                // Messergebnisse auf Störungen überprüfen.
                try
                {
                    _incidentService.ProcessResults(results);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error($"Fehler bei der Störungserkennung: {ex.Message}");
                }

                // Netzwerkqualität auswerten.
                try
                {
                    _qualityService.AddResults(results);

                    if (_qualityReportTimer.Elapsed.TotalSeconds >= _settings.Quality.ReportIntervalSeconds)
                    {
                        var metrics = _qualityService.CalculateMetrics();
                        _snapshots.PublishQuality(metrics);
                        PrintQualityReport(metrics);
                        _databaseService.SaveQualityMetrics(metrics);
                        _qualityReportTimer.Restart();
                    }
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error($"Fehler bei der Qualitätsüberwachung: {ex.Message}");
                }

                Console.WriteLine();

            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Reguläre Beendigung
        }
        finally
        {
            ConsoleHelper.Info("Netzwerküberwachung beendet.");
        }
    }

    private void PrintResult(PingResult result)
    {
        string targetInfo =
            $"{result.TargetName,-15} | " +
            $"{result.TargetAddress,-18} | " +
            $"{result.TargetType,-3} | ";

        if (!result.IsReachable)
        {
            ConsoleHelper.Error(targetInfo + result.Status);

            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                ConsoleHelper.Warning(result.ErrorMessage);

            return;
        }

        if (result.LatencyMs >= _settings.LatencyWarningMilliseconds)
        {
            ConsoleHelper.Warning(targetInfo + $"{result.LatencyMs} ms | Hohe Latenz");
            return;
        }

        ConsoleHelper.Success(
            targetInfo + $"{result.LatencyMs} ms",
            routine: true
        );
    }

    private void PrintQualityReport(IEnumerable<QualityMetric> metrics)
    {
        if (ConsoleHelper.IsWindowsService)
        return;

        Console.WriteLine();
        ConsoleHelper.Info(new string('=', 65));
        ConsoleHelper.Info($"NETZWERKQUALITÄT | Letzte {_settings.Quality.WindowSeconds} Sekunden");
        ConsoleHelper.Info(new string('=', 65));

        foreach (var metric in metrics)
        {
            string message =
                $"{metric.TargetName,-15} | " +
                $"{metric.TargetType,-3} | " +
                $"Loss: {metric.PacketLossPercent:F2} % | " +
                $"Avg: {metric.AvgLatencyMs?.ToString("F1") ?? "N/A"} ms | " +
                $"Jitter: {metric.JitterMs?.ToString("F1") ?? "N/A"} ms | " +
                $"Samples: {metric.TotalSamples} | " +
                metric.QualityStatus;

            switch (metric.QualityStatus)
            {
                case "CRITICAL":
                    ConsoleHelper.Error(message);
                    break;
                case "WARNING":
                    ConsoleHelper.Warning(message);
                    break;
                case "GOOD":
                    ConsoleHelper.Success(message);
                    break;
                default:
                    ConsoleHelper.Info(message);
                    break;
            }
        }

        ConsoleHelper.Info(new string('=', 65));
        Console.WriteLine();
    }
}
