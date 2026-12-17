using CaritNetworkMonitor;
using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;
using CaritNetworkMonitor.Services;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http;
using CaritNetworkMonitor.Services;

var monitorStartedAt = DateTimeOffset.UtcNow;

var monitorUptime =
    System.Diagnostics.Stopwatch.StartNew();

bool isWindowsService =
    OperatingSystem.IsWindows() &&
    WindowsServiceHelpers.IsWindowsService();

var paths = new StoragePaths(isWindowsService);

try
{
    ConsoleHelper.Configure(paths);

    string configPath = Path.Combine(
        paths.ConfigurationDirectory,
        "appsettings.json");

    if (!File.Exists(configPath))
    {
        throw new FileNotFoundException(
            $"Konfiguration nicht gefunden: {configPath}");
    }

    var builder = WebApplication.CreateBuilder(
        new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = paths.ConfigurationDirectory,
            WebRootPath = Path.Combine(
                AppContext.BaseDirectory,
                "wwwroot")
        });

    int dashboardPort =
    builder.Configuration.GetValue<int>("Dashboard:Port", 8765);

    if (dashboardPort < 1 || dashboardPort > 65535)
    {
        throw new InvalidOperationException(
            "Ungültiger Dashboard-Port.");
    }

    builder.WebHost.ConfigureKestrel(options =>
    {
        options.ListenLocalhost(dashboardPort);
    });

    // Windows-Dienstintegration
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = "CaritNetworkMonitor";
    });

    // Konfiguration laden
    var applicationSettings = builder.Configuration
        .GetSection("Application")
        .Get<ApplicationSettings>()
        ?? new ApplicationSettings();

    var monitoringSettings = builder.Configuration
        .GetSection("Monitoring")
        .Get<MonitoringSettings>()
        ?? new MonitoringSettings();
    
    var retentionSettings = builder.Configuration
        .GetSection("Retention")
        .Get<RetentionSettings>()
        ?? new RetentionSettings();

    // Grundlegende Konfigurationsprüfung
    if (monitoringSettings.IntervalSeconds <= 0 ||
        monitoringSettings.TimeoutMilliseconds <= 0 ||
        monitoringSettings.FailureThreshold <= 0 ||
        monitoringSettings.Quality.WindowSeconds <= 0 ||
        monitoringSettings.Quality.ReportIntervalSeconds <= 0 ||
        monitoringSettings.Quality.MinimumSamples <= 0)
    {
        throw new InvalidOperationException(
            "Ungültige Monitoring-Konfiguration.");
    }

    if (monitoringSettings.Dns.Enabled &&
        (monitoringSettings.Dns.IntervalSeconds <= 0 ||
         monitoringSettings.Dns.TimeoutMilliseconds <= 0))
    {
        throw new InvalidOperationException(
            "Ungültige DNS-Konfiguration.");
    }

    if (monitoringSettings.Http.Enabled &&
        (monitoringSettings.Http.IntervalSeconds <= 0 ||
         monitoringSettings.Http.TimeoutMilliseconds <= 0))
    {
        throw new InvalidOperationException(
            "Ungültige HTTPS-Konfiguration.");
    }

    if (monitoringSettings.Diagnosis.Enabled &&
        (monitoringSettings.Diagnosis.IntervalSeconds <= 0 ||
         monitoringSettings.Diagnosis.ConfirmationSeconds < 0))
    {
        throw new InvalidOperationException(
            "Ungültige Diagnose-Konfiguration.");
    }

    // Konsolenausgabe bzw. Logdatei
    ConsoleHelper.ShowHeader(applicationSettings);

    ConsoleHelper.Success("Konfiguration geladen.");

    ConsoleHelper.Info(
        $"Betriebsmodus: " +
        $"{(isWindowsService ? "Windows-Dienst" : "Konsole")}");

    ConsoleHelper.Info(
        $"Konfiguration: {configPath}");

    ConsoleHelper.Info(
        $"Datenverzeichnis: {paths.DataDirectory}");

    // Einstellungen registrieren
    builder.Services.AddSingleton(paths);
    builder.Services.AddSingleton(applicationSettings);
    builder.Services.AddSingleton(monitoringSettings);

    builder.Services.Configure<HostOptions>(options =>
    {
        options.ShutdownTimeout =
            TimeSpan.FromSeconds(30);

        options.ServicesStartConcurrently = false;
    });

    // Datenbank
    builder.Services.AddSingleton<DatabaseService>();

    // Monitoring-Services
    builder.Services.AddSingleton<PingService>();
    builder.Services.AddSingleton<IncidentService>();
    builder.Services.AddSingleton<QualityService>();
    builder.Services.AddSingleton<DnsService>();
    builder.Services.AddSingleton<HttpService>();

    // Diagnose-Services
    builder.Services.AddSingleton<MonitoringSnapshotService>();
    builder.Services.AddSingleton<DiagnosisService>();
    builder.Services.AddSingleton<DashboardService>();
    builder.Services.AddSingleton<HistoryService>();
    builder.Services.AddSingleton(retentionSettings);
    builder.Services.AddSingleton<IncidentHistoryService>(
        _ => new IncidentHistoryService(
            Path.Combine(
                paths.DataDirectory,
                "CaritNetworkMonitor.db"
            )
        )
    );

    builder.Services.AddSingleton<CsvExportService>(
        _ => new CsvExportService(
            Path.Combine(
                paths.DataDirectory,
                "CaritNetworkMonitor.db"
            )
        )
    );

    builder.Services.AddSingleton<RetentionWorker>();

    builder.Services.AddHostedService<RetentionWorker>(
        provider => provider.GetRequiredService<RetentionWorker>()
    );

    // Datenbank zuerst initialisieren
    builder.Services
        .AddHostedService<DatabaseInitializationService>();

    // Danach Monitoring starten
    builder.Services.AddHostedService<Worker>();
    builder.Services.AddHostedService<DnsWorker>();
    builder.Services.AddHostedService<HttpWorker>();
    builder.Services.AddHostedService<DiagnosisWorker>();

    // Überwachungsziele anzeigen
    ConsoleHelper.Info(
        "Konfigurierte Ping-Überwachungsziele:");

    foreach (var target in monitoringSettings.Targets)
    {
        if (target.Enabled)
        {
            ConsoleHelper.Success(
                $"{target.Name} | " +
                $"{target.Address} | {target.Type}");
        }
        else
        {
            ConsoleHelper.Warning(
                $"{target.Name} ist deaktiviert.");
        }
    }

        var app = builder.Build();

        // Nur lokale Hostnamen zulassen
        app.Use(async (context, next) =>
        {
            string host = context.Request.Host.Host;

            if (!host.Equals(
                    "localhost",
                    StringComparison.OrdinalIgnoreCase) &&
                host != "127.0.0.1" &&
                host != "::1" &&
                host != "[::1]")
            {
                context.Response.StatusCode = 400;
                return;
            }

            await next();
        });

        // Weboberfläche bereitstellen
        app.UseDefaultFiles();

        app.UseStaticFiles();

        // REST-API
        app.MapGet("/api/overview",
            (DashboardService dashboard, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";

            try
            {
                return Results.Ok(
                    dashboard.GetOverview());
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                return Results.Problem(
                    title: "Datenbank momentan nicht verfügbar.",
                    statusCode: 503);
            }
        });

        ConsoleHelper.Success(
            $"Webdashboard: http://localhost:{dashboardPort}");

            // Verfügbare Ziele für historische Auswertungen
            app.MapGet("/api/history/targets",
                (HistoryService history, HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                return Results.Ok(history.GetTargets());
            });

            // Historische Messwerte
            app.MapGet("/api/history",
                (
                    string? target,
                    int? hours,
                    HistoryService history,
                    HttpContext context
                ) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                if (string.IsNullOrWhiteSpace(target))
                {
                    return Results.BadRequest(new
                    {
                        error = "Kein Überwachungsziel ausgewählt."
                    });
                }

                try
                {
                    return Results.Ok(
                        history.GetHistory(
                            target,
                            hours ?? 1));
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new
                    {
                        error = ex.Message
                    });
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    return Results.Problem(
                        title: "Historische Messwerte momentan nicht verfügbar.",
                        statusCode: 503);
                }
            });


        app.MapGet("/api/incidents", IResult (
            HttpContext context,
            IncidentHistoryService service,
            string? kind,
            int? days,
            string? code,
            string? status,
            int? page) =>
        {
            context.Response.Headers["Cache-Control"] = "no-store";

            try
            {
                var result = service.GetHistory(
                    kind ?? "diagnosis",
                    days ?? 1,
                    code ?? "",
                    status ?? "",
                    page ?? 1
                );

                return Results.Ok(result);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new
                {
                    error = ex.Message
                });
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                return Results.Problem(
                    title: "Datenbank vorübergehend nicht verfügbar.",
                    statusCode: 503
                );
            }
        });

        app.MapGet("/api/runtime", () =>
        {
            return Results.Ok(new
                {
                    StartedAt = monitorStartedAt,
                    UptimeSeconds = (long)monitorUptime.Elapsed.TotalSeconds,
                    IsWindowsService = paths.IsWindowsService
                });
            });


        app.MapGet("/api/export", IResult (
            HttpContext context,
            CsvExportService service,
            string kind,
            DateTimeOffset from,
            DateTimeOffset to) =>
        {
            context.Response.Headers["Cache-Control"] =
                "no-store";

            try
            {
                var result = service.Export(
                    kind,
                    from,
                    to);

                return Results.File(
                    result.Content,
                    contentType: "text/csv; charset=utf-8",
                    fileDownloadName: result.FileName);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new
                {
                    error = ex.Message
                });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new
                {
                    error = ex.Message
                });
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                return Results.Problem(
                    title: "Datenbank vorübergehend nicht verfügbar.",
                    statusCode: 503);
            }
        });

        app.MapGet("/api/retention", (
            HttpContext context,
            RetentionWorker worker) =>
        {
            context.Response.Headers["Cache-Control"] =
                "no-store";

            return Results.Ok(worker.GetStatus());
        });

        app.Run();

    ConsoleHelper.Info(
        "Carit Network Monitor beendet.");
}
catch (Exception ex)
{
    ConsoleHelper.Error(
        $"Schwerwiegender Anwendungsfehler: {ex}");

    Environment.ExitCode = 1;
}