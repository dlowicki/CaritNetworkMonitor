using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;
using CaritNetworkMonitor.Services;

namespace CaritNetworkMonitor;

public class HttpWorker : MonitorBackgroundService
{
    private readonly HttpService _httpService;
    private readonly DatabaseService _databaseService;
    private readonly HttpSettings _settings;
    private readonly MonitoringSnapshotService _snapshots;

    public HttpWorker(
        HttpService httpService,
        DatabaseService databaseService,
        MonitoringSettings settings,
        MonitoringSnapshotService snapshots)
    {
        _httpService = httpService;
        _databaseService = databaseService;
        _settings = settings.Http;
        _snapshots = snapshots;
    }

    protected override async Task RunMonitoringAsync(
    CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            ConsoleHelper.Info("HTTPS-Überwachung ist deaktiviert.");
            return;
        }

        var targets = _settings.Targets.Where(target => target.Enabled).ToList();
        if (targets.Count == 0)
        {
            ConsoleHelper.Warning("Keine aktiven HTTPS-Überwachungsziele.");
            return;
        }

        if (_settings.IntervalSeconds <= 0 || _settings.TimeoutMilliseconds <= 0)
        {
            ConsoleHelper.Error("Ungültige HTTPS-Konfiguration.");
            return;
        }

        ConsoleHelper.Success("HTTPS-Überwachung gestartet.");
        ConsoleHelper.Info($"Aktive HTTPS-Ziele: {targets.Count}");
        ConsoleHelper.Info($"HTTPS-Messintervall: {_settings.IntervalSeconds} Sekunden");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.IntervalSeconds));
        try
        {
            do
            {
                var tasks = targets.Select(target =>
                    _httpService.CheckAsync(target, _settings.TimeoutMilliseconds, stoppingToken));

                var results = await Task.WhenAll(tasks);
                _snapshots.PublishHttp(results);
                
                foreach (var result in results)
                    PrintResult(result);

                try
                {
                    _databaseService.SaveHttpMeasurements(results);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error($"HTTPS-Datenbankfehler: {ex.Message}");
                }

            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Reguläre Beendigung
        }
        finally
        {
            ConsoleHelper.Info("HTTPS-Überwachung beendet.");
        }
    }

    private void PrintResult(HttpResult result)
    {
        string statusCode = result.StatusCode?.ToString() ?? "N/A";
        string message =
            $"HTTPS | {result.TargetName,-20} | HTTP: {statusCode,-3} | " +
            $"{result.ResponseTimeMs,5} ms | {result.ResultCode}";

        if (result.IsSuccessful)
            ConsoleHelper.Success(message, routine: true);
        else
        {
            ConsoleHelper.Error(message);
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                ConsoleHelper.Warning($"HTTPS | {result.TargetName} | {result.ErrorMessage}");
        }
    }
}
