using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace CaritNetworkMonitor.Services;

public sealed record CsvExportResult(
    string FileName,
    byte[] Content,
    int RowCount
);

public sealed class CsvExportService
{
    private readonly string _databasePath;

    private const int MaxRows = 100_000;
    private const int MaxCharacters = 10_000_000;

    public CsvExportService(string databasePath)
    {
        _databasePath = databasePath;
    }

    public CsvExportResult Export(
        string kind,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        if (from >= to)
        {
            throw new ArgumentException(
                "Der Beginn muss vor dem Ende liegen.");
        }

        if (to - from > TimeSpan.FromDays(90))
        {
            throw new ArgumentException(
                "Ein Export darf maximal 90 Tage umfassen.");
        }

        var source = kind switch
        {
            "ping" => ("Measurements", "Timestamp"),
            "dns" => ("DnsMeasurements", "Timestamp"),
            "https" => ("HttpMeasurements", "Timestamp"),
            "quality" => ("QualityMetrics", "Timestamp"),
            "diagnosis" => ("DiagnosisEvents", "StartTime"),
            "incidents" => ("Incidents", "StartTime"),

            _ => throw new ArgumentException(
                "Ungültiger Exporttyp.")
        };

        var connectionString =
            new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Mode = SqliteOpenMode.ReadOnly,
                DefaultTimeout = 5
            };

        using var connection =
            new SqliteConnection(
                connectionString.ToString());

        connection.Open();

        using var command = connection.CreateCommand();

        string table = source.Item1;
        string timeColumn = source.Item2;

        command.CommandText = $"""
            SELECT *
            FROM {table}
            WHERE {timeColumn} >= $from
              AND {timeColumn} < $to
            ORDER BY {timeColumn}, Id
            LIMIT $limit;
            """;

        command.Parameters.AddWithValue(
            "$from",
            from.UtcDateTime.ToString("O"));

        command.Parameters.AddWithValue(
            "$to",
            to.UtcDateTime.ToString("O"));

        command.Parameters.AddWithValue(
            "$limit",
            MaxRows + 1);

        using var reader = command.ExecuteReader();

        var csv = new StringBuilder();

        // Spaltenüberschriften
        for (int i = 0; i < reader.FieldCount; i++)
        {
            if (i > 0)
            {
                csv.Append(';');
            }

            AppendField(csv, reader.GetName(i));
        }

        csv.Append("\r\n");

        int rowCount = 0;

        // Datenzeilen
        while (reader.Read())
        {
            rowCount++;

            if (rowCount > MaxRows)
            {
                throw new InvalidOperationException(
                    "Der Export enthält zu viele Datensätze. " +
                    "Bitte einen kleineren Zeitraum auswählen.");
            }

            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (i > 0)
                {
                    csv.Append(';');
                }

                AppendField(csv, reader.GetValue(i));
            }

            csv.Append("\r\n");

            if (csv.Length > MaxCharacters)
            {
                throw new InvalidOperationException(
                    "Die Exportdatei ist zu groß. " +
                    "Bitte einen kleineren Zeitraum auswählen.");
            }
        }

        // UTF-8 BOM für eine bessere Excel-Kompatibilität
        byte[] content = Encoding.UTF8.GetBytes(
            "\uFEFF" + csv.ToString());

        string fileName =
            $"CaritNetworkMonitor_{kind}_" +
            $"{from.UtcDateTime:yyyyMMdd_HHmmss}_" +
            $"{to.UtcDateTime:yyyyMMdd_HHmmss}_UTC.csv";

        return new CsvExportResult(
            fileName,
            content,
            rowCount);
    }

    private static void AppendField(
        StringBuilder csv,
        object? value)
    {
        if (value is null || value == DBNull.Value)
        {
            csv.Append("\"\"");
            return;
        }

        string text;

        if (value is string stringValue)
        {
            text = ProtectSpreadsheetText(stringValue);
        }
        else
        {
            text = Convert.ToString(
                value,
                CultureInfo.GetCultureInfo("de-DE"))
                ?? "";
        }

        csv.Append('"');

        csv.Append(
            text.Replace("\"", "\"\""));

        csv.Append('"');
    }

    private static string ProtectSpreadsheetText(
        string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        string trimmed = text.TrimStart();

        const string formulaCharacters =
            "=+-@＝＋－＠";

        if (char.IsControl(text[0]) ||
            (
                trimmed.Length > 0 &&
                formulaCharacters.Contains(trimmed[0])
            ))
        {
            return "[Text] " + text;
        }

        return text;
    }
}