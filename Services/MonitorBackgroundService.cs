using CaritNetworkMonitor.Helpers;

namespace CaritNetworkMonitor.Services;

public abstract class MonitorBackgroundService
    : BackgroundService
{
    protected sealed override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        try
        {
            await RunMonitoringAsync(stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Reguläre Beendigung
        }
        catch (Exception ex)
        {
            ConsoleHelper.Error(
                $"Schwerwiegender Fehler in " +
                $"{GetType().Name}: {ex}");

            if (ConsoleHelper.IsWindowsService)
            {
                // Windows-Dienstwiederherstellung auslösen.
                Environment.Exit(1);
            }

            throw;
        }
    }

    protected abstract Task RunMonitoringAsync(
        CancellationToken stoppingToken);
}