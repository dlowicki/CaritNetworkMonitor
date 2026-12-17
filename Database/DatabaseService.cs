using Microsoft.Data.Sqlite;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Database;

public partial class DatabaseService
{
    private readonly string _databasePath;

    public DatabaseService(StoragePaths paths)
    {
        _databasePath = Path.Combine(
            paths.DataDirectory,
            "CaritNetworkMonitor.db"
        );
    }

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);

        using var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();

        // WAL-Modus für parallele Lese- und Schreibzugriffe.
        command.CommandText = "PRAGMA journal_mode=WAL;";
        command.ExecuteScalar();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Measurements (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp TEXT NOT NULL,
                TargetName TEXT NOT NULL,
                TargetAddress TEXT NOT NULL,
                IsReachable INTEGER NOT NULL,
                LatencyMs INTEGER
            );

            CREATE INDEX IF NOT EXISTS IX_Measurements_Timestamp
            ON Measurements (Timestamp);

            CREATE INDEX IF NOT EXISTS IX_Measurements_Target_Timestamp
            ON Measurements (TargetAddress, Timestamp);
            """;
        command.ExecuteNonQuery();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Incidents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TargetName TEXT NOT NULL,
                TargetAddress TEXT NOT NULL,
                IncidentType TEXT NOT NULL,
                StartTime TEXT NOT NULL,
                EndTime TEXT,
                DurationSeconds REAL,
                Status TEXT NOT NULL DEFAULT 'OPEN'
            );

            CREATE INDEX IF NOT EXISTS IX_Incidents_StartTime
            ON Incidents (StartTime);

            CREATE INDEX IF NOT EXISTS IX_Incidents_Status
            ON Incidents (Status);
            """;
        command.ExecuteNonQuery();

        // Offene Störungen aus einem vorherigen Lauf nicht fälschlich
        // mit einer geschätzten Ausfallzeit bis zum Neustart abschließen.
        command.CommandText = """
            UPDATE Incidents
            SET Status = 'INTERRUPTED'
            WHERE Status = 'OPEN';
            """;
        command.ExecuteNonQuery();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS QualityMetrics (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp TEXT NOT NULL,
                WindowStart TEXT NOT NULL,
                TargetName TEXT NOT NULL,
                TargetAddress TEXT NOT NULL,
                TargetType TEXT NOT NULL,
                TotalSamples INTEGER NOT NULL,
                SuccessfulSamples INTEGER NOT NULL,
                FailedSamples INTEGER NOT NULL,
                PacketLossPercent REAL NOT NULL,
                MinLatencyMs REAL,
                MaxLatencyMs REAL,
                AvgLatencyMs REAL,
                JitterMs REAL,
                QualityStatus TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_QualityMetrics_Timestamp
            ON QualityMetrics (Timestamp);

            CREATE INDEX IF NOT EXISTS IX_QualityMetrics_Target_Timestamp
            ON QualityMetrics (TargetAddress, Timestamp);
            """;
        command.ExecuteNonQuery();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS DnsMeasurements (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp TEXT NOT NULL,
                TargetName TEXT NOT NULL,
                DnsServer TEXT NOT NULL,
                Query TEXT NOT NULL,
                IsSuccessful INTEGER NOT NULL,
                ResponseTimeMs INTEGER NOT NULL,
                ResponseCode TEXT NOT NULL,
                ResolvedAddresses TEXT,
                ErrorMessage TEXT
            );

            CREATE INDEX IF NOT EXISTS IX_DnsMeasurements_Timestamp
            ON DnsMeasurements (Timestamp);

            CREATE INDEX IF NOT EXISTS IX_DnsMeasurements_Server_Timestamp
            ON DnsMeasurements (DnsServer, Timestamp);
            """;
        command.ExecuteNonQuery();

        command.CommandText = """
            CREATE TABLE IF NOT EXISTS HttpMeasurements (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp TEXT NOT NULL,
                TargetName TEXT NOT NULL,
                Url TEXT NOT NULL,
                FinalUrl TEXT,
                IsSuccessful INTEGER NOT NULL,
                ResponseTimeMs INTEGER NOT NULL,
                StatusCode INTEGER,
                ExpectedStatusCode INTEGER NOT NULL,
                ResultCode TEXT NOT NULL,
                ErrorMessage TEXT
            );

            CREATE INDEX IF NOT EXISTS IX_HttpMeasurements_Timestamp
            ON HttpMeasurements (Timestamp);

            CREATE INDEX IF NOT EXISTS IX_HttpMeasurements_Url_Timestamp
            ON HttpMeasurements (Url, Timestamp);
            """;
        command.ExecuteNonQuery();

        InitializeDiagnoses(command);
        ConsoleHelper.Success("Datenbank initialisiert.");
        ConsoleHelper.Info($"Datenbankpfad: {_databasePath}");
    }

    public void SaveMeasurements(IEnumerable<PingResult> results)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Measurements (
                Timestamp, TargetName, TargetAddress, IsReachable, LatencyMs
            )
            VALUES (
                $timestamp, $targetName, $targetAddress, $isReachable, $latencyMs
            );
            """;

        var timestamp = command.Parameters.Add("$timestamp", SqliteType.Text);
        var targetName = command.Parameters.Add("$targetName", SqliteType.Text);
        var targetAddress = command.Parameters.Add("$targetAddress", SqliteType.Text);
        var isReachable = command.Parameters.Add("$isReachable", SqliteType.Integer);
        var latencyMs = command.Parameters.Add("$latencyMs", SqliteType.Integer);
        command.Prepare();

        foreach (var result in results)
        {
            timestamp.Value = result.Timestamp.ToString("O");
            targetName.Value = result.TargetName;
            targetAddress.Value = result.TargetAddress;
            isReachable.Value = result.IsReachable ? 1 : 0;
            latencyMs.Value = (object?)result.LatencyMs ?? DBNull.Value;
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public long CreateIncident(Incident incident)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO Incidents (
                TargetName, TargetAddress, IncidentType, StartTime, Status
            )
            VALUES (
                $targetName, $targetAddress, $incidentType, $startTime, 'OPEN'
            );

            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("$targetName", incident.TargetName);
        command.Parameters.AddWithValue("$targetAddress", incident.TargetAddress);
        command.Parameters.AddWithValue("$incidentType", incident.IncidentType);
        command.Parameters.AddWithValue("$startTime", incident.StartTime.ToString("O"));

        return Convert.ToInt64(command.ExecuteScalar());
    }

    public void CloseIncident(Incident incident)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();

        command.CommandText = """
            UPDATE Incidents
            SET EndTime = $endTime,
                DurationSeconds = $durationSeconds,
                Status = 'CLOSED'
            WHERE Id = $id AND Status = 'OPEN';
            """;

        command.Parameters.AddWithValue("$endTime", incident.EndTime!.Value.ToString("O"));
        command.Parameters.AddWithValue("$durationSeconds", incident.DurationSeconds!.Value);
        command.Parameters.AddWithValue("$id", incident.Id);
        command.ExecuteNonQuery();
    }

    public void SaveQualityMetrics(IEnumerable<QualityMetric> metrics)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath}");
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();

        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO QualityMetrics (
                Timestamp, WindowStart, TargetName, TargetAddress, TargetType,
                TotalSamples, SuccessfulSamples, FailedSamples, PacketLossPercent,
                MinLatencyMs, MaxLatencyMs, AvgLatencyMs, JitterMs, QualityStatus
            )
            VALUES (
                $timestamp, $windowStart, $targetName, $targetAddress, $targetType,
                $totalSamples, $successfulSamples, $failedSamples, $packetLoss,
                $minLatency, $maxLatency, $avgLatency, $jitter, $qualityStatus
            );
            """;

        foreach (var metric in metrics)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$timestamp", metric.Timestamp.ToString("O"));
            command.Parameters.AddWithValue("$windowStart", metric.WindowStart.ToString("O"));
            command.Parameters.AddWithValue("$targetName", metric.TargetName);
            command.Parameters.AddWithValue("$targetAddress", metric.TargetAddress);
            command.Parameters.AddWithValue("$targetType", metric.TargetType);
            command.Parameters.AddWithValue("$totalSamples", metric.TotalSamples);
            command.Parameters.AddWithValue("$successfulSamples", metric.SuccessfulSamples);
            command.Parameters.AddWithValue("$failedSamples", metric.FailedSamples);
            command.Parameters.AddWithValue("$packetLoss", metric.PacketLossPercent);
            command.Parameters.AddWithValue("$minLatency", (object?)metric.MinLatencyMs ?? DBNull.Value);
            command.Parameters.AddWithValue("$maxLatency", (object?)metric.MaxLatencyMs ?? DBNull.Value);
            command.Parameters.AddWithValue("$avgLatency", (object?)metric.AvgLatencyMs ?? DBNull.Value);
            command.Parameters.AddWithValue("$jitter", (object?)metric.JitterMs ?? DBNull.Value);
            command.Parameters.AddWithValue("$qualityStatus", metric.QualityStatus);

            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void SaveDnsMeasurements(IEnumerable<DnsResult> results)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath};Default Timeout=2");
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO DnsMeasurements (
                Timestamp, TargetName, DnsServer, Query, IsSuccessful,
                ResponseTimeMs, ResponseCode, ResolvedAddresses, ErrorMessage
            )
            VALUES (
                $timestamp, $targetName, $dnsServer, $query, $isSuccessful,
                $responseTime, $responseCode, $resolvedAddresses, $errorMessage
            );
            """;

        foreach (var result in results)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$timestamp", result.Timestamp.ToString("O"));
            command.Parameters.AddWithValue("$targetName", result.TargetName);
            command.Parameters.AddWithValue("$dnsServer", result.DnsServer);
            command.Parameters.AddWithValue("$query", result.Query);
            command.Parameters.AddWithValue("$isSuccessful", result.IsSuccessful ? 1 : 0);
            command.Parameters.AddWithValue("$responseTime", result.ResponseTimeMs);
            command.Parameters.AddWithValue("$responseCode", result.ResponseCode);
            command.Parameters.AddWithValue("$resolvedAddresses", (object?)result.ResolvedAddresses ?? DBNull.Value);
            command.Parameters.AddWithValue("$errorMessage", (object?)result.ErrorMessage ?? DBNull.Value);

            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void SaveHttpMeasurements(IEnumerable<HttpResult> results)
    {
        using var connection = new SqliteConnection($"Data Source={_databasePath};Default Timeout=2");
        connection.Open();

        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO HttpMeasurements (
                Timestamp, TargetName, Url, FinalUrl, IsSuccessful,
                ResponseTimeMs, StatusCode, ExpectedStatusCode, ResultCode, ErrorMessage
            )
            VALUES (
                $timestamp, $targetName, $url, $finalUrl, $isSuccessful,
                $responseTime, $statusCode, $expectedStatusCode, $resultCode, $errorMessage
            );
            """;

        foreach (var result in results)
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$timestamp", result.Timestamp.ToString("O"));
            command.Parameters.AddWithValue("$targetName", result.TargetName);
            command.Parameters.AddWithValue("$url", result.Url);
            command.Parameters.AddWithValue("$finalUrl", (object?)result.FinalUrl ?? DBNull.Value);
            command.Parameters.AddWithValue("$isSuccessful", result.IsSuccessful ? 1 : 0);
            command.Parameters.AddWithValue("$responseTime", result.ResponseTimeMs);
            command.Parameters.AddWithValue("$statusCode", (object?)result.StatusCode ?? DBNull.Value);
            command.Parameters.AddWithValue("$expectedStatusCode", result.ExpectedStatusCode);
            command.Parameters.AddWithValue("$resultCode", result.ResultCode);
            command.Parameters.AddWithValue("$errorMessage", (object?)result.ErrorMessage ?? DBNull.Value);

            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}
