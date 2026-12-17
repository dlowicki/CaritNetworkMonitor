using System.Diagnostics;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Helpers;

public static class ConsoleHelper
{
    private static readonly object _consoleLock = new();

    private static string? _logPath;

    private const long MaxLogSize = 5 * 1024 * 1024;

    private const int BackupCount = 3;

    public static bool IsWindowsService { get; private set; }

    public static void Configure(StoragePaths paths)
    {
        IsWindowsService = paths.IsWindowsService;

        if (!IsWindowsService)
            return;

        Directory.CreateDirectory(paths.LogDirectory);

        _logPath = Path.Combine(
            paths.LogDirectory,
            "NetworkMonitor.log"
        );
    }

    public static void ShowHeader(ApplicationSettings settings)
    {
        if (IsWindowsService)
        {
            Info(new string('=', 65));
            Info("CARIT NETWORK MONITOR");
            Info($"Version: {settings.Version}");
            Info($"Kunde: {settings.Customer}");
            Info($"Standort: {settings.Location}");
            Info($"Computer: {Environment.MachineName}");
            Info($"Startzeit: {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
            Info(new string('=', 65));

            return;
        }

        Console.ForegroundColor = ConsoleColor.Cyan;

        Console.WriteLine(new string('=', 65));
        Console.WriteLine("                  CARIT NETWORK MONITOR");
        Console.WriteLine(new string('=', 65));

        Console.ResetColor();

        Console.WriteLine($" Version   : {settings.Version}");
        Console.WriteLine($" Kunde     : {settings.Customer}");
        Console.WriteLine($" Standort  : {settings.Location}");
        Console.WriteLine($" Computer  : {Environment.MachineName}");
        Console.WriteLine($" Startzeit : {DateTime.Now:dd.MM.yyyy HH:mm:ss}");

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(new string('=', 65));
        Console.ResetColor();

        Console.WriteLine();
    }

    public static void Info(string message)
    {
        Write("INFO", message, ConsoleColor.Cyan);
    }

    public static void Success(
        string message,
        bool routine = false)
    {
        if (IsWindowsService && routine)
            return;

        Write(" OK ", message, ConsoleColor.Green);
    }

    public static void Warning(string message)
    {
        Write("WARN", message, ConsoleColor.Yellow);
    }

    public static void Error(string message)
    {
        Write("FAIL", message, ConsoleColor.Red);
    }

    private static void Write(
        string level,
        string message,
        ConsoleColor color)
    {
        lock (_consoleLock)
        {
            if (IsWindowsService)
            {
                WriteToFile(level, message);
                return;
            }

            try
            {
                Console.ForegroundColor =
                    ConsoleColor.DarkGray;

                Console.Write(
                    $"[{DateTime.Now:HH:mm:ss}] ");

                Console.ForegroundColor = color;

                Console.Write($"[{level}] ");

                Console.ResetColor();

                Console.WriteLine(message);
            }
            finally
            {
                Console.ResetColor();
            }
        }
    }

    private static void WriteToFile(
        string level,
        string message)
    {
        if (_logPath == null)
            return;

        try
        {
            RotateLogIfRequired();

            string line =
                $"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] " +
                $"[{level}] {message}";

            File.AppendAllText(
                _logPath,
                line + Environment.NewLine);
        }
        catch (Exception ex)
        {
            // Ein Logfehler soll die Überwachung nicht beenden.
            Trace.TraceError(
                $"Protokollierungsfehler: {ex.Message}");
        }
    }

    private static void RotateLogIfRequired()
    {
        if (_logPath == null ||
            !File.Exists(_logPath))
        {
            return;
        }

        var fileInfo = new FileInfo(_logPath);

        if (fileInfo.Length < MaxLogSize)
            return;

        string oldest = $"{_logPath}.{BackupCount}";

        if (File.Exists(oldest))
            File.Delete(oldest);

        for (int i = BackupCount - 1; i >= 1; i--)
        {
            string source = $"{_logPath}.{i}";
            string destination = $"{_logPath}.{i + 1}";

            if (File.Exists(source))
            {
                File.Move(
                    source,
                    destination,
                    overwrite: true);
            }
        }

        File.Move(
            _logPath,
            $"{_logPath}.1",
            overwrite: true);
    }
}