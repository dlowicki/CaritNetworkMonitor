using System.Globalization;
using Microsoft.Data.Sqlite;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class DashboardService
{
    private readonly StoragePaths _paths;
    private readonly ApplicationSettings _application;
    private readonly MonitoringSettings _monitoring;
    private readonly MonitoringSnapshotService _snapshots;
    private readonly DiagnosisService _diagnosis;

    public DashboardService(
        StoragePaths paths,
        ApplicationSettings application,
        MonitoringSettings monitoring,
        MonitoringSnapshotService snapshots,
        DiagnosisService diagnosis)
    {
        _paths = paths;
        _application = application;
        _monitoring = monitoring;
        _snapshots = snapshots;
        _diagnosis = diagnosis;
    }

    public object GetOverview()
    {
        var connectionString =
            new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(
                    _paths.DataDirectory,
                    "CaritNetworkMonitor.db"),

                Mode = SqliteOpenMode.ReadOnly,
                DefaultTimeout = 2
            };

        using var connection = new SqliteConnection(
            connectionString.ToString());

        connection.Open();

        var targets = new List<DashboardTarget>();

        // Ping-Messwerte
        foreach (var target in _monitoring.Targets
                     .Where(x => x.Enabled))
        {
            targets.Add(ReadTarget(
                connection,
                """
                SELECT Timestamp,
                       IsReachable,
                       LatencyMs,
                       CASE
                           WHEN IsReachable = 1 THEN 'SUCCESS'
                           ELSE 'FAILED'
                       END
                FROM Measurements
                WHERE TargetName = $name
                  AND TargetAddress = $address
                ORDER BY Timestamp DESC, Id DESC
                LIMIT 1;
                """,
                target.Name,
                target.Address,
                target.Type,
                2.0 * _monitoring.IntervalSeconds +
                _monitoring.TimeoutMilliseconds / 1000.0 + 5
            ));
        }

        // DNS-Messwerte
        if (_monitoring.Dns.Enabled)
        {
            foreach (var target in _monitoring.Dns.Targets
                         .Where(x => x.Enabled))
            {
                string server =
                    string.IsNullOrWhiteSpace(target.Server)
                        ? "SYSTEM"
                        : target.Server;

                targets.Add(ReadTarget(
                    connection,
                    """
                    SELECT Timestamp,
                           IsSuccessful,
                           ResponseTimeMs,
                           ResponseCode
                    FROM DnsMeasurements
                    WHERE TargetName = $name
                      AND DnsServer = $address
                      AND Query = $query
                    ORDER BY Timestamp DESC, Id DESC
                    LIMIT 1;
                    """,
                    target.Name,
                    server,
                    "DNS",
                    2.0 * _monitoring.Dns.IntervalSeconds +
                    _monitoring.Dns.TimeoutMilliseconds / 1000.0 + 5,
                    target.Query
                ));
            }
        }

        // HTTPS-Messwerte
        if (_monitoring.Http.Enabled)
        {
            foreach (var target in _monitoring.Http.Targets
                         .Where(x => x.Enabled))
            {
                targets.Add(ReadTarget(
                    connection,
                    """
                    SELECT Timestamp,
                           IsSuccessful,
                           ResponseTimeMs,
                           ResultCode ||
                           CASE
                               WHEN StatusCode IS NULL THEN ''
                               ELSE ' / HTTP ' || StatusCode
                           END
                    FROM HttpMeasurements
                    WHERE TargetName = $name
                      AND Url = $address
                    ORDER BY Timestamp DESC, Id DESC
                    LIMIT 1;
                    """,
                    target.Name,
                    target.Url,
                    "HTTPS",
                    2.0 * _monitoring.Http.IntervalSeconds +
                    _monitoring.Http.TimeoutMilliseconds / 1000.0 + 5
                ));
            }
        }

        var snapshot = _snapshots.Read();

        var diagnosis = _diagnosis.Evaluate(snapshot);

        return new
        {
            application = _application,

            computer = Environment.MachineName,

            timestamp = DateTime.UtcNow,

            serviceMode = _paths.IsWindowsService,

            diagnosisEnabled = _monitoring.Diagnosis.Enabled,

            diagnosis,

            groups = new[]
            {
                CreateGroup("LAN", snapshot.Lan),
                CreateGroup("WAN", snapshot.Wan),
                CreateGroup("DNS", snapshot.Dns),
                CreateGroup("HTTPS", snapshot.Http),
                CreateGroup("Qualität", snapshot.Quality)
            },

            targets,

            recentEvents = ReadRecentEvents(connection)
        };
    }

    private static object CreateGroup(
        string name,
        ProbeSummary summary)
    {
        return new
        {
            name,
            status = summary.State.ToString(),
            details = summary.Details,
            timestamp = summary.ObservedAt == DateTime.MinValue
                ? (DateTime?)null
                : summary.ObservedAt
        };
    }

    private static DashboardTarget ReadTarget(
        SqliteConnection connection,
        string sql,
        string name,
        string address,
        string type,
        double maxAgeSeconds,
        string? query = null)
    {
        using var command = connection.CreateCommand();

        command.CommandText = sql;

        command.Parameters.AddWithValue(
            "$name", name);

        command.Parameters.AddWithValue(
            "$address", address);

        if (query != null)
        {
            command.Parameters.AddWithValue(
                "$query", query);
        }

        using var reader = command.ExecuteReader();

        if (!reader.Read())
        {
            return new DashboardTarget(
                name, address, type,
                "UNKNOWN", null, null,
                "Noch keine Messwerte"
            );
        }

        bool timestampValid = DateTime.TryParse(
            reader.GetString(0),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var timestamp);

        bool success = reader.GetInt64(1) == 1;

        double? responseTime = reader.IsDBNull(2)
            ? null
            : Convert.ToDouble(reader.GetValue(2));

        string? details = reader.IsDBNull(3)
            ? null
            : reader.GetString(3);

        double age =
            (DateTime.UtcNow - timestamp.ToUniversalTime())
                .TotalSeconds;

        bool stale = !timestampValid ||
                     age < 0 ||
                     age > maxAgeSeconds;

        return new DashboardTarget(
            name,
            address,
            type,
            stale ? "STALE" : success ? "ONLINE" : "FAILED",
            responseTime,
            timestampValid
                ? timestamp.ToUniversalTime()
                : null,
            details
        );
    }

    private static List<object> ReadRecentEvents(
        SqliteConnection connection)
    {
        var events = new List<object>();

        using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT Id,
                   Code,
                   Description,
                   StartTime,
                   EndTime,
                   DurationSeconds,
                   Status
            FROM DiagnosisEvents
            ORDER BY Id DESC
            LIMIT 10;
            """;

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            events.Add(new
            {
                id = reader.GetInt64(0),

                code = reader.GetString(1),

                description = reader.GetString(2),

                startTime = reader.GetString(3),

                endTime = reader.IsDBNull(4)
                    ? null
                    : reader.GetString(4),

                durationSeconds = reader.IsDBNull(5)
                    ? (double?)null
                    : reader.GetDouble(5),

                status = reader.GetString(6)
            });
        }

        return events;
    }
}