using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;

namespace CaritNetworkMonitor.Services;

public class DatabaseInitializationService : IHostedService
{
    private readonly DatabaseService _database;

    public DatabaseInitializationService(
        DatabaseService database)
    {
        _database = database;
    }

    public Task StartAsync(
        CancellationToken cancellationToken)
    {
        ConsoleHelper.Info(
            "Initialisiere SQLite-Datenbank...");

        _database.Initialize();

        return Task.CompletedTask;
    }

    public Task StopAsync(
        CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}