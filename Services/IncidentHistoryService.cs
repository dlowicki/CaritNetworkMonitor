using Microsoft.Data.Sqlite;

namespace CaritNetworkMonitor.Services;

public sealed record IncidentHistoryEntry(
    long Id,
    string Code,
    string Description,
    string? Evidence,
    string StartTime,
    string? EndTime,
    double? DurationSeconds,
    string Status,
    string? EndReason
);

public sealed record IncidentHistoryPage(
    string Kind,
    int Page,
    int PageSize,
    bool HasMore,
    string From,
    string To,
    IReadOnlyList<string> Codes,
    IReadOnlyList<IncidentHistoryEntry> Items
);

public sealed class IncidentHistoryService
{
    private readonly string _databasePath;

    private const int PageSize = 50;

    public IncidentHistoryService(string databasePath)
    {
        _databasePath = databasePath;
    }

    public IncidentHistoryPage GetHistory(
        string kind,
        int days,
        string code,
        string status,
        int page)
    {
        if (kind is not ("diagnosis" or "ping"))
        {
            throw new ArgumentException(
                "Ungültige Überwachungsart.");
        }

        if (days is not (1 or 7 or 30 or 90))
        {
            throw new ArgumentException(
                "Ungültiger Zeitraum.");
        }

        if (status is not ("" or "OPEN" or "CLOSED" or "INTERRUPTED"))
        {
            throw new ArgumentException(
                "Ungültiger Status.");
        }

        if (page < 1 || page > 1000)
        {
            throw new ArgumentException(
                "Ungültige Seitennummer.");
        }

        if (code.Length > 80)
        {
            throw new ArgumentException(
                "Ungültiger Störungscode.");
        }

        DateTime to = DateTime.UtcNow;
        DateTime from = to.AddDays(-days);

        bool isDiagnosis = kind == "diagnosis";

        string table = isDiagnosis
            ? "DiagnosisEvents"
            : "Incidents";

        string codeColumn = isDiagnosis
            ? "Code"
            : "IncidentType";

        string columns = isDiagnosis
            ? """
              Id,
              Code,
              Description,
              Evidence,
              StartTime,
              EndTime,
              DurationSeconds,
              Status,
              EndReason
              """
            : """
              Id,
              IncidentType,
              TargetName || ' (' || TargetAddress || ')',
              NULL,
              StartTime,
              EndTime,
              DurationSeconds,
              Status,
              NULL
              """;

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = 2
        };

        using var connection =
            new SqliteConnection(connectionString.ToString());

        connection.Open();

        var codes = new List<string>();

        using (var codeCommand = connection.CreateCommand())
        {
            codeCommand.CommandText = $"""
                SELECT DISTINCT {codeColumn}
                FROM {table}
                ORDER BY {codeColumn};
                """;

            using var codeReader = codeCommand.ExecuteReader();

            while (codeReader.Read())
            {
                codes.Add(codeReader.GetString(0));
            }
        }

        using var command = connection.CreateCommand();

        command.CommandText = $"""
            SELECT {columns}
            FROM {table}
            WHERE StartTime <= $to

              AND (
                    StartTime >= $from
                    OR EndTime > $from
                    OR (
                        Status = 'OPEN'
                        AND EndTime IS NULL
                    )
                  )

              AND (
                    $status = ''
                    OR Status = $status
                  )

              AND (
                    $code = '*'

                    OR (
                        $code = ''
                        AND (
                            {codeColumn} NOT IN ('HEALTHY', 'UNKNOWN')
                            OR $kind = 'ping'
                        )
                    )

                    OR {codeColumn} = $code
                  )

            ORDER BY StartTime DESC, Id DESC

            LIMIT $limit OFFSET $offset;
            """;

        command.Parameters.AddWithValue(
            "$from", from.ToString("O"));

        command.Parameters.AddWithValue(
            "$to", to.ToString("O"));

        command.Parameters.AddWithValue(
            "$kind", kind);

        command.Parameters.AddWithValue(
            "$code", code);

        command.Parameters.AddWithValue(
            "$status", status);

        command.Parameters.AddWithValue(
            "$limit", PageSize + 1);

        command.Parameters.AddWithValue(
            "$offset", (page - 1) * PageSize);

        var entries = new List<IncidentHistoryEntry>();

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            entries.Add(new IncidentHistoryEntry(
                Id: reader.GetInt64(0),
                Code: reader.GetString(1),
                Description: reader.GetString(2),
                Evidence: reader.IsDBNull(3)
                    ? null
                    : reader.GetString(3),
                StartTime: reader.GetString(4),
                EndTime: reader.IsDBNull(5)
                    ? null
                    : reader.GetString(5),
                DurationSeconds: reader.IsDBNull(6)
                    ? null
                    : reader.GetDouble(6),
                Status: reader.GetString(7),
                EndReason: reader.IsDBNull(8)
                    ? null
                    : reader.GetString(8)
            ));
        }

        bool hasMore = entries.Count > PageSize;

        if (hasMore)
        {
            entries.RemoveAt(entries.Count - 1);
        }

        return new IncidentHistoryPage(
            Kind: kind,
            Page: page,
            PageSize: PageSize,
            HasMore: hasMore,
            From: from.ToString("O"),
            To: to.ToString("O"),
            Codes: codes,
            Items: entries
        );
    }
}