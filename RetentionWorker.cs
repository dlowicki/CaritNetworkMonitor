using System.Globalization;
using CaritNetworkMonitor.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CaritNetworkMonitor;

public sealed record RetentionTableResult(
    string Table,
    int RetentionDays,
    long Rows,
    string Status
);

public sealed record RetentionRunResult(
    DateTime StartedAt,
    DateTime EndedAt,
    bool DryRun,
    string Status,
    IReadOnlyList<RetentionTableResult> Tables
);

public sealed class RetentionWorker : BackgroundService
{
    private readonly RetentionSettings _settings;
    private readonly ILogger<RetentionWorker> _logger;

    private readonly string _databasePath;

    private volatile bool _running;

    private volatile RetentionRunResult? _lastRun;

    private sealed record RetentionRule(
        string Table,
        string TimeColumn,
        int Days,
        bool ProtectEvents
    );

    public RetentionWorker(
        RetentionSettings settings,
        StoragePaths paths,
        ILogger<RetentionWorker> logger)
    {
        _settings = settings;
        _logger = logger;

        _databasePath = Path.Combine(
            paths.DataDirectory,
            "CaritNetworkMonitor.db"
        );
    }

    private RetentionRule[] GetRules()
    {
        return
        [
            new(
                "Measurements",
                "Timestamp",
                _settings.PingRetentionDays,
                false),

            new(
                "DnsMeasurements",
                "Timestamp",
                _settings.DnsRetentionDays,
                false),

            new(
                "HttpMeasurements",
                "Timestamp",
                _settings.HttpRetentionDays,
                false),

            new(
                "QualityMetrics",
                "Timestamp",
                _settings.QualityRetentionDays,
                false),

            new(
                "Incidents",
                "StartTime",
                _settings.IncidentRetentionDays,
                true),

            new(
                "DiagnosisEvents",
                "StartTime",
                _settings.DiagnosisRetentionDays,
                true)
        ];
    }

    private string? ValidateSettings()
    {
        if (_settings.IntervalHours is < 1 or > 168)
        {
            return "Ungültiges Bereinigungsintervall.";
        }

        if (_settings.InitialDelaySeconds is < 10 or > 3600)
        {
            return "Ungültige Startverzögerung.";
        }

        if (_settings.BatchSize is < 100 or > 10000)
        {
            return "Ungültige Paketgröße.";
        }

        if (_settings.MaxBatchesPerTable is < 1 or > 5000)
        {
            return "Ungültige maximale Paketanzahl.";
        }

        foreach (var rule in GetRules())
        {
            if (rule.Days is < 1 or > 3650)
            {
                return $"Ungültige Aufbewahrungszeit: {rule.Table}";
            }
        }

        return null;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation(
                "Automatische Datenbankbereinigung deaktiviert.");

            return;
        }

        string? validationError = ValidateSettings();

        if (validationError is not null)
        {
            _logger.LogError(
                "Datenbankbereinigung nicht gestartet: {Error}",
                validationError);

            return;
        }

        _logger.LogInformation(
            "Datenbankbereinigung aktiviert. Testmodus: {DryRun}",
            _settings.DryRun);

        try
        {
            await Task.Delay(
                TimeSpan.FromSeconds(
                    _settings.InitialDelaySeconds),
                stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);

                await Task.Delay(
                    TimeSpan.FromHours(
                        _settings.IntervalHours),
                    stoppingToken);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Datenbankbereinigung beendet.");
        }
    }

    private async Task RunOnceAsync(
        CancellationToken cancellationToken)
    {
        DateTime startedAt = DateTime.UtcNow;

        var results = new List<RetentionTableResult>();

        string runStatus = "COMPLETED";

        _running = true;

        _logger.LogInformation(
            "Datenbankbereinigung gestartet. Testmodus: {DryRun}",
            _settings.DryRun);

        try
        {
            var connectionString =
                new SqliteConnectionStringBuilder
                {
                    DataSource = _databasePath,

                    Mode = _settings.DryRun
                        ? SqliteOpenMode.ReadOnly
                        : SqliteOpenMode.ReadWrite,

                    DefaultTimeout = 2
                };

            using var connection =
                new SqliteConnection(
                    connectionString.ToString());

            connection.Open();

            foreach (var rule in GetRules())
            {
                cancellationToken.ThrowIfCancellationRequested();

                long affectedRows = 0;

                string tableStatus = _settings.DryRun
                    ? "PREVIEW"
                    : "COMPLETED";

                string cutoff = startedAt
                    .AddDays(-rule.Days)
                    .ToString(
                        "O",
                        CultureInfo.InvariantCulture);

                string condition =
                    $"{rule.TimeColumn} < $cutoff";

                if (rule.ProtectEvents)
                {
                    condition += """

                        AND Status IN ('CLOSED', 'INTERRUPTED')
                        AND EndTime IS NOT NULL
                        AND EndTime < $cutoff
                        """;
                }

                try
                {
                    if (_settings.DryRun)
                    {
                        using var command =
                            connection.CreateCommand();

                        command.CommandText = $"""
                            SELECT COUNT(*)
                            FROM {rule.Table}
                            WHERE {condition};
                            """;

                        command.Parameters.AddWithValue(
                            "$cutoff",
                            cutoff);

                        affectedRows = Convert.ToInt64(
                            command.ExecuteScalar());
                    }
                    else
                    {
                        for (
                            int batch = 0;
                            batch < _settings.MaxBatchesPerTable;
                            batch++)
                        {
                            cancellationToken
                                .ThrowIfCancellationRequested();

                            int deletedRows;

                            using (
                                var command =
                                    connection.CreateCommand())
                            {
                                command.CommandText = $"""
                                    DELETE FROM {rule.Table}
                                    WHERE Id IN (
                                        SELECT Id
                                        FROM {rule.Table}
                                        WHERE {condition}
                                        ORDER BY {rule.TimeColumn}, Id
                                        LIMIT $batchSize
                                    );
                                    """;

                                command.Parameters.AddWithValue(
                                    "$cutoff",
                                    cutoff);

                                command.Parameters.AddWithValue(
                                    "$batchSize",
                                    _settings.BatchSize);

                                deletedRows =
                                    command.ExecuteNonQuery();
                            }

                            affectedRows += deletedRows;

                            if (deletedRows < _settings.BatchSize)
                            {
                                break;
                            }

                            if (
                                batch ==
                                _settings.MaxBatchesPerTable - 1)
                            {
                                tableStatus = "LIMIT_REACHED";
                                runStatus = "LIMIT_REACHED";
                            }

                            // Kurze Pause für andere DB-Zugriffe
                            await Task.Delay(
                                50,
                                cancellationToken);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    tableStatus = "CANCELLED";
                    throw;
                }
                catch
                {
                    tableStatus = "FAILED";
                    throw;
                }
                finally
                {
                    results.Add(
                        new RetentionTableResult(
                            rule.Table,
                            rule.Days,
                            affectedRows,
                            tableStatus));

                    _logger.LogInformation(
                        "Retention: {Table} | " +
                        "{Days} Tage | {Rows} Datensätze | " +
                        "Status: {Status} | Testmodus: {DryRun}",

                        rule.Table,
                        rule.Days,
                        affectedRows,
                        tableStatus,
                        _settings.DryRun);
                }
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            runStatus = "CANCELLED";
        }
        catch (Exception ex)
        {
            runStatus = "FAILED";

            _logger.LogError(
                ex,
                "Fehler während der Datenbankbereinigung.");
        }
        finally
        {
            _lastRun = new RetentionRunResult(
                startedAt,
                DateTime.UtcNow,
                _settings.DryRun,
                runStatus,
                results.ToArray());

            _running = false;

            _logger.LogInformation(
                "Datenbankbereinigung beendet. Status: {Status}",
                runStatus);
        }
    }

    private static long? GetFileSize(string path)
    {
        try
        {
            var file = new FileInfo(path);

            return file.Exists
                ? file.Length
                : 0;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public object GetStatus()
    {
        return new
        {
            Enabled = _settings.Enabled,

            DryRun = _settings.DryRun,

            IntervalHours = _settings.IntervalHours,

            Running = _running,

            ValidationError = ValidateSettings(),

            DatabaseBytes = GetFileSize(_databasePath),

            WalBytes = GetFileSize(
                _databasePath + "-wal"),

            ShmBytes = GetFileSize(
                _databasePath + "-shm"),

            LastRun = _lastRun,

            Rules = GetRules().Select(rule => new
            {
                rule.Table,
                RetentionDays = rule.Days
            }).ToArray()
        };
    }
}