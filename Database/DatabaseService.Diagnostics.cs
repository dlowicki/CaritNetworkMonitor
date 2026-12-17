using Microsoft.Data.Sqlite;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Database;

public partial class DatabaseService
{
    private void InitializeDiagnoses(
        SqliteCommand command)
    {
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS DiagnosisEvents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Code TEXT NOT NULL,
                Description TEXT NOT NULL,
                Evidence TEXT NOT NULL,
                StartTime TEXT NOT NULL,
                EndTime TEXT,
                DurationSeconds REAL,
                Status TEXT NOT NULL DEFAULT 'OPEN',
                EndReason TEXT
            );

            CREATE INDEX IF NOT EXISTS
                IX_DiagnosisEvents_StartTime
            ON DiagnosisEvents (StartTime);

            CREATE INDEX IF NOT EXISTS
                IX_DiagnosisEvents_Code
            ON DiagnosisEvents (Code, StartTime);

            UPDATE DiagnosisEvents
            SET Status = 'INTERRUPTED',
                EndReason = 'MONITOR_RESTARTED'
            WHERE Status = 'OPEN';
            """;

        command.ExecuteNonQuery();
    }

    public long SwitchDiagnosis(
        long? previousId,
        DateTime? previousStart,
        DiagnosisResult diagnosis,
        DateTime start)
    {
        using var connection = new SqliteConnection(
            $"Data Source={_databasePath};Default Timeout=2"
        );

        connection.Open();

        using var transaction =
            connection.BeginTransaction();

        // Vorherige Diagnose abschließen
        if (previousId.HasValue)
        {
            using var close = connection.CreateCommand();

            close.Transaction = transaction;

            close.CommandText = """
                UPDATE DiagnosisEvents
                SET
                    EndTime = $end,
                    DurationSeconds = $duration,
                    Status = $status,
                    EndReason = $reason
                WHERE Id = $id
                  AND Status = 'OPEN';
                """;

            bool interrupted =
                diagnosis.Code == "UNKNOWN" ||
                !previousStart.HasValue;

            close.Parameters.AddWithValue(
                "$end", start.ToString("O"));

            close.Parameters.AddWithValue(
                "$duration",
                interrupted
                    ? (object)DBNull.Value
                    : Math.Max(
                        0,
                        (start - previousStart!.Value)
                            .TotalSeconds));

            close.Parameters.AddWithValue(
                "$status",
                interrupted ? "INTERRUPTED" : "CLOSED");

            close.Parameters.AddWithValue(
                "$reason",
                interrupted
                    ? "INSUFFICIENT_EVIDENCE"
                    : "STATE_CHANGED");

            close.Parameters.AddWithValue(
                "$id", previousId.Value);

            if (close.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException(
                    "Vorherige Diagnose nicht gefunden.");
            }
        }

        // Neue Diagnose speichern
        using var insert = connection.CreateCommand();

        insert.Transaction = transaction;

        insert.CommandText = """
            INSERT INTO DiagnosisEvents (
                Code,
                Description,
                Evidence,
                StartTime,
                Status
            )
            VALUES (
                $code,
                $description,
                $evidence,
                $start,
                'OPEN'
            );
            """;

        insert.Parameters.AddWithValue(
            "$code", diagnosis.Code);

        insert.Parameters.AddWithValue(
            "$description", diagnosis.Description);

        insert.Parameters.AddWithValue(
            "$evidence", diagnosis.Evidence);

        insert.Parameters.AddWithValue(
            "$start", start.ToString("O"));

        insert.ExecuteNonQuery();

        using var idCommand =
            connection.CreateCommand();

        idCommand.Transaction = transaction;

        idCommand.CommandText =
            "SELECT last_insert_rowid();";

        long id = Convert.ToInt64(
            idCommand.ExecuteScalar());

        transaction.Commit();

        return id;
    }

    public void InterruptDiagnosis(
        long id,
        DateTime stoppedAt)
    {
        using var connection = new SqliteConnection(
            $"Data Source={_databasePath};Default Timeout=2"
        );

        connection.Open();

        using var command = connection.CreateCommand();

        command.CommandText = """
            UPDATE DiagnosisEvents
            SET
                Status = 'INTERRUPTED',
                EndTime = $end,
                DurationSeconds = NULL,
                EndReason = 'MONITOR_STOPPED'
            WHERE Id = $id
              AND Status = 'OPEN';
            """;

        command.Parameters.AddWithValue(
            "$end", stoppedAt.ToString("O"));

        command.Parameters.AddWithValue(
            "$id", id);

        command.ExecuteNonQuery();
    }
}