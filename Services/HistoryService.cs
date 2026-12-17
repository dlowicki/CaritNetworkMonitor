using Microsoft.Data.Sqlite;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public sealed record HistoryTarget(
    string Id,
    string Name,
    string Address,
    string Type,
    string Kind,
    int IntervalSeconds,
    string? Query = null
);

public sealed record HistoryPoint(
    DateTime StartTime,
    int Samples,
    int Successful,
    int LatencySamples,
    double? MinLatencyMs,
    double? AvgLatencyMs,
    double? MaxLatencyMs,
    double? JitterMs,
    int JitterPairs
)
{
    public double? LossPercent =>
        Samples > 0
            ? 100.0 * (Samples - Successful) / Samples
            : null;
}

public class HistoryService
{
    private readonly StoragePaths _paths;
    private readonly MonitoringSettings _settings;

    public HistoryService(
        StoragePaths paths,
        MonitoringSettings settings)
    {
        _paths = paths;
        _settings = settings;
    }

    public List<HistoryTarget> GetTargets()
    {
        var targets = new List<HistoryTarget>();

        for (int i = 0; i < _settings.Targets.Count; i++)
        {
            var target = _settings.Targets[i];

            if (!target.Enabled)
                continue;

            targets.Add(new HistoryTarget(
                $"ping-{i}",
                target.Name,
                target.Address,
                target.Type,
                "PING",
                _settings.IntervalSeconds
            ));
        }

        if (_settings.Dns.Enabled)
        {
            for (int i = 0;
                 i < _settings.Dns.Targets.Count;
                 i++)
            {
                var target = _settings.Dns.Targets[i];

                if (!target.Enabled)
                    continue;

                targets.Add(new HistoryTarget(
                    $"dns-{i}",
                    target.Name,
                    string.IsNullOrWhiteSpace(target.Server)
                        ? "SYSTEM"
                        : target.Server,
                    "DNS",
                    "DNS",
                    _settings.Dns.IntervalSeconds,
                    target.Query
                ));
            }
        }

        if (_settings.Http.Enabled)
        {
            for (int i = 0;
                 i < _settings.Http.Targets.Count;
                 i++)
            {
                var target = _settings.Http.Targets[i];

                if (!target.Enabled)
                    continue;

                targets.Add(new HistoryTarget(
                    $"http-{i}",
                    target.Name,
                    target.Url,
                    "HTTPS",
                    "HTTPS",
                    _settings.Http.IntervalSeconds
                ));
            }
        }

        return targets;
    }

    public object GetHistory(
        string targetId,
        int hours)
    {
        var target = GetTargets()
            .FirstOrDefault(x => x.Id == targetId)
            ?? throw new ArgumentException(
                "Unbekanntes Überwachungsziel.");

        int bucketSeconds = hours switch
        {
            1 => 15,
            6 => 60,
            24 => 300,
            168 => 1800,

            _ => throw new ArgumentException(
                "Ungültiger Zeitraum.")
        };

        long endEpoch =
            DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        long startEpoch =
            endEpoch - hours * 3600L;

        var start = DateTimeOffset
            .FromUnixTimeSeconds(startEpoch)
            .UtcDateTime;

        var end = DateTimeOffset
            .FromUnixTimeSeconds(endEpoch)
            .UtcDateTime;

        int bucketCount =
            hours * 3600 / bucketSeconds;

        // Leere Zeitabschnitte vorbereiten.
        // Fehlende Messungen werden nicht als 0 ms gewertet.
        var points = Enumerable.Range(0, bucketCount)
            .Select(i => new HistoryPoint(
                start.AddSeconds(i * bucketSeconds),
                0, 0, 0,
                null, null, null, null,
                0
            ))
            .ToArray();

        var connectionString =
            new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(
                    _paths.DataDirectory,
                    "CaritNetworkMonitor.db"),

                Mode = SqliteOpenMode.ReadOnly,
                DefaultTimeout = 2
            };

        using var connection =
            new SqliteConnection(
                connectionString.ToString());

        connection.Open();

        // Nur fest definierte Tabellen und Spalten zulassen.
        // Sämtliche Benutzereingaben bleiben SQL-Parameter.
        var source = target.Kind switch
        {
            "PING" => (
                Table: "Measurements",
                Address: "TargetAddress",
                Success: "IsReachable",
                Latency: "LatencyMs",
                Extra: ""
            ),

            "DNS" => (
                Table: "DnsMeasurements",
                Address: "DnsServer",
                Success: "IsSuccessful",
                Latency: "ResponseTimeMs",
                Extra: "AND Query = $query"
            ),

            "HTTPS" => (
                Table: "HttpMeasurements",
                Address: "Url",
                Success: "IsSuccessful",
                Latency: "ResponseTimeMs",
                Extra: ""
            ),

            _ => throw new ArgumentException(
                "Ungültige Überwachungsmethode.")
        };

        using var command = connection.CreateCommand();

        command.CommandText = $$"""
            WITH samples AS (
                SELECT
                    Id,
                    Timestamp,
                    CAST(strftime('%s', Timestamp)
                        AS INTEGER) AS epoch,
                    {{source.Success}} AS success,
                    {{source.Latency}} AS latency
                FROM {{source.Table}}
                WHERE TargetName = $name
                  AND {{source.Address}} = $address
                  AND Timestamp >= $start
                  AND Timestamp < $end
                  {{source.Extra}}
            ),
            ordered AS (
                SELECT *,
                    LAG(epoch) OVER w AS prev_epoch,
                    LAG(success) OVER w AS prev_success,
                    LAG(latency) OVER w AS prev_latency
                FROM samples
                WINDOW w AS (ORDER BY Timestamp, Id)
            ),
            bucketed AS (
                SELECT
                    CAST((epoch - $startEpoch) / $bucket
                        AS INTEGER) AS bucket,
                    success,
                    latency,
                    CASE
                        WHEN $isPing = 1
                         AND success = 1
                         AND prev_success = 1
                         AND epoch - prev_epoch
                             BETWEEN 0 AND $maxGap
                        THEN ABS(latency - prev_latency)
                    END AS jitter
                FROM ordered
            )
            SELECT
                bucket,
                COUNT(*),
                SUM(CASE WHEN success = 1
                         THEN 1 ELSE 0 END),
                COUNT(CASE WHEN success = 1
                           THEN latency END),
                MIN(CASE WHEN success = 1
                         THEN latency END),
                AVG(CASE WHEN success = 1
                         THEN latency END),
                MAX(CASE WHEN success = 1
                         THEN latency END),
                AVG(jitter),
                COUNT(jitter)
            FROM bucketed
            GROUP BY bucket
            ORDER BY bucket;
            """;

        command.Parameters.AddWithValue(
            "$name", target.Name);

        command.Parameters.AddWithValue(
            "$address", target.Address);

        command.Parameters.AddWithValue(
            "$start", start.ToString("O"));

        command.Parameters.AddWithValue(
            "$end", end.ToString("O"));

        command.Parameters.AddWithValue(
            "$startEpoch", startEpoch);

        command.Parameters.AddWithValue(
            "$bucket", bucketSeconds);

        command.Parameters.AddWithValue(
            "$isPing", target.Kind == "PING" ? 1 : 0);

        command.Parameters.AddWithValue(
            "$maxGap",
            2.0 * target.IntervalSeconds + 1);

        if (target.Kind == "DNS")
        {
            command.Parameters.AddWithValue(
                "$query", target.Query ?? "");
        }

        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (reader.IsDBNull(0))
                    continue;

                int index = reader.GetInt32(0);

                if (index < 0 ||
                    index >= points.Length)
                {
                    continue;
                }

                points[index] = new HistoryPoint(
                    start.AddSeconds(
                        index * bucketSeconds),

                    reader.GetInt32(1),
                    reader.GetInt32(2),
                    reader.GetInt32(3),

                    ReadDouble(reader, 4),
                    ReadDouble(reader, 5),
                    ReadDouble(reader, 6),
                    ReadDouble(reader, 7),

                    reader.GetInt32(8)
                );
            }
        }

        // Gewichtete Gesamtstatistik
        long totalSamples =
            points.Sum(x => (long)x.Samples);

        long successful =
            points.Sum(x => (long)x.Successful);

        long latencySamples =
            points.Sum(x => (long)x.LatencySamples);

        long jitterPairs =
            points.Sum(x => (long)x.JitterPairs);

        double expectedSamples =
            target.IntervalSeconds > 0
                ? hours * 3600.0 /
                    target.IntervalSeconds
                : 0;

        var summary = new
        {
            totalSamples,
            successful,

            failed = totalSamples - successful,

            successPercent = totalSamples > 0
                ? (double?)(
                    100.0 * successful / totalSamples)
                : null,

            lossPercent = totalSamples > 0
                ? (double?)(
                    100.0 * (totalSamples - successful)
                    / totalSamples)
                : null,

            minLatencyMs =
                points.Min(x => x.MinLatencyMs),

            maxLatencyMs =
                points.Max(x => x.MaxLatencyMs),

            avgLatencyMs = latencySamples > 0
                ? (double?)(
                    points.Sum(x =>
                        (x.AvgLatencyMs ?? 0) *
                        x.LatencySamples)
                    / latencySamples)
                : null,

            avgJitterMs = jitterPairs > 0
                ? (double?)(
                    points.Sum(x =>
                        (x.JitterMs ?? 0) *
                        x.JitterPairs)
                    / jitterPairs)
                : null,

            expectedSamples,

            coveragePercent = expectedSamples > 0
                ? (double?)(
                    100.0 * totalSamples /
                    expectedSamples)
                : null
        };

        var events = ReadEvents(
            connection, start, end);

        return new
        {
            target,
            start,
            end,
            bucketSeconds,
            summary,
            points,
            events = events.Take(100),
            eventsTruncated = events.Count > 100
        };
    }

    private static double? ReadDouble(
        SqliteDataReader reader,
        int index)
    {
        return reader.IsDBNull(index)
            ? null
            : reader.GetDouble(index);
    }

    private static List<object> ReadEvents(
        SqliteConnection connection,
        DateTime start,
        DateTime end)
    {
        var events = new List<object>();

        using var command =
            connection.CreateCommand();

        command.CommandText = """
            SELECT
                Code,
                Description,
                StartTime,
                EndTime
            FROM DiagnosisEvents
            WHERE StartTime >= $start
              AND StartTime < $end
              AND Code NOT IN ('HEALTHY', 'UNKNOWN')
            ORDER BY StartTime
            LIMIT 101;
            """;

        command.Parameters.AddWithValue(
            "$start", start.ToString("O"));

        command.Parameters.AddWithValue(
            "$end", end.ToString("O"));

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            events.Add(new
            {
                code = reader.GetString(0),

                description = reader.GetString(1),

                startTime = reader.GetString(2),

                endTime = reader.IsDBNull(3)
                    ? null
                    : reader.GetString(3)
            });
        }

        return events;
    }
}