using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;
using CaritNetworkMonitor.Services;

namespace CaritNetworkMonitor;

public class DnsWorker : MonitorBackgroundService
{
    private readonly DnsService _dnsService;
    private readonly DatabaseService _databaseService;
    private readonly DnsSettings _settings;
    private readonly MonitoringSnapshotService _snapshots;

    public DnsWorker(
        DnsService dnsService,
        DatabaseService databaseService,
        MonitoringSettings settings,
        MonitoringSnapshotService snapshots)
    {
        _dnsService = dnsService;
        _databaseService = databaseService;
        _settings = settings.Dns;
        _snapshots = snapshots;
    }

    protected override async Task RunMonitoringAsync(
    CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            ConsoleHelper.Info("DNS-Überwachung ist deaktiviert.");
            return;
        }

        var targets = _settings.Targets.Where(target => target.Enabled).ToList();
        if (targets.Count == 0)
        {
            ConsoleHelper.Warning("Keine aktiven DNS-Überwachungsziele.");
            return;
        }

        if (_settings.IntervalSeconds <= 0 || _settings.TimeoutMilliseconds <= 0)
        {
            ConsoleHelper.Error("Ungültige DNS-Konfiguration.");
            return;
        }

        ConsoleHelper.Success("DNS-Überwachung gestartet.");
        ConsoleHelper.Info($"Aktive DNS-Ziele: {targets.Count}");
        ConsoleHelper.Info($"DNS-Messintervall: {_settings.IntervalSeconds} Sekunden");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.IntervalSeconds));
        try
        {
            do
            {
                var tasks = targets.Select(target =>
                    _dnsService.CheckAsync(target, _settings.TimeoutMilliseconds, stoppingToken));

                var results = await Task.WhenAll(tasks);
                _snapshots.PublishDns(results);

                foreach (var result in results)
                    PrintResult(result);

                try
                {
                    _databaseService.SaveDnsMeasurements(results);
                }
                catch (Exception ex)
                {
                    ConsoleHelper.Error($"DNS-Datenbankfehler: {ex.Message}");
                }

            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Reguläre Beendigung
        }
        finally
        {
            ConsoleHelper.Info("DNS-Überwachung beendet.");
        }
    }

    private void PrintResult(DnsResult result)
    {
        string message =
            $"DNS | {result.TargetName,-18} | {result.DnsServer,-15} | " +
            $"{result.Query,-25} | {result.ResponseTimeMs} ms | {result.ResponseCode}";

        if (result.IsSuccessful)
            ConsoleHelper.Success(message, routine: true);
        else
        {
            ConsoleHelper.Error(message);
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                ConsoleHelper.Warning($"DNS | {result.ErrorMessage}");
        }
    }
}
