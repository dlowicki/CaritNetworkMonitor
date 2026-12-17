using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class MonitoringSnapshotService
{
    private readonly object _gate = new();
    private readonly MonitoringSettings _settings;

    private ProbeSummary? _lan;
    private ProbeSummary? _wan;
    private ProbeSummary? _dns;
    private ProbeSummary? _http;
    private ProbeSummary? _quality;

    public MonitoringSnapshotService(
        MonitoringSettings settings)
    {
        _settings = settings;
    }

    private double PingAge =>
        2.0 * _settings.IntervalSeconds +
        _settings.TimeoutMilliseconds / 1000.0 + 5;

    private double DnsAge =>
        2.0 * _settings.Dns.IntervalSeconds +
        _settings.Dns.TimeoutMilliseconds / 1000.0 + 5;

    private double HttpAge =>
        2.0 * _settings.Http.IntervalSeconds +
        _settings.Http.TimeoutMilliseconds / 1000.0 + 5;

    private double QualityAge =>
        2.0 * _settings.Quality.ReportIntervalSeconds +
        _settings.TimeoutMilliseconds / 1000.0 + 5;

    private static ProbeState Aggregate(
        int total,
        int success,
        int unknown)
    {
        if (total == 0 || unknown > 0)
            return ProbeState.Unknown;

        if (success == total)
            return ProbeState.Good;

        if (success == 0)
            return ProbeState.Down;

        return ProbeState.Partial;
    }

    private static ProbeSummary Track(
        ProbeSummary? previous,
        ProbeSummary current,
        double maxGapSeconds)
    {
        if (previous != null &&
            previous.State == current.State &&
            previous.HttpReplies == current.HttpReplies &&
            previous.AllTlsErrors == current.AllTlsErrors &&
            previous.AllDnsErrors == current.AllDnsErrors &&
            current.ObservedAt >= previous.ObservedAt &&
            (current.ObservedAt - previous.ObservedAt)
                .TotalSeconds <= maxGapSeconds)
        {
            return current with
            {
                ChangedAt = previous.ChangedAt
            };
        }

        return current;
    }

    private static ProbeSummary SummarizePing(
        PingResult[] results)
    {
        if (results.Length == 0)
        {
            return ProbeSummary.Missing(
                ProbeState.Unknown,
                "Keine Messwerte");
        }

        int success = results.Count(x => x.IsReachable);

        int unknown = results.Count(
            x => x.Status.Equals(
                "Error",
                StringComparison.OrdinalIgnoreCase));

        var timestamp = results.Min(x => x.Timestamp);

        return new ProbeSummary(
            Aggregate(results.Length, success, unknown),
            timestamp,
            timestamp,
            $"ICMP: {success}/{results.Length} erreichbar, " +
            $"{unknown} technische Fehler"
        );
    }

    public void PublishPing(
        IEnumerable<PingResult> results)
    {
        var all = results.ToArray();

        var lan = SummarizePing(
            all.Where(x => x.TargetType.Equals(
                "LAN",
                StringComparison.OrdinalIgnoreCase))
                .ToArray());

        var wan = SummarizePing(
            all.Where(x => x.TargetType.Equals(
                "WAN",
                StringComparison.OrdinalIgnoreCase))
                .ToArray());

        lock (_gate)
        {
            _lan = Track(_lan, lan, PingAge);
            _wan = Track(_wan, wan, PingAge);
        }
    }

    public void PublishDns(
        IEnumerable<DnsResult> results)
    {
        var all = results.ToArray();

        if (all.Length == 0)
            return;

        int success = all.Count(x => x.IsSuccessful);

        int unknown = all.Count(
            x => x.ResponseCode == "ERROR");

        var timestamp = all.Min(x => x.Timestamp);

        var summary = new ProbeSummary(
            Aggregate(all.Length, success, unknown),
            timestamp,
            timestamp,
            $"DNS: {success}/{all.Length} erfolgreich; " +
            string.Join(", ", all.Select(
                x => $"{x.TargetName}={x.ResponseCode}"))
        );

        lock (_gate)
        {
            _dns = Track(_dns, summary, DnsAge);
        }
    }

    public void PublishHttp(
        IEnumerable<HttpResult> results)
    {
        var all = results.ToArray();

        if (all.Length == 0)
            return;

        int success = all.Count(x => x.IsSuccessful);

        int unknown = all.Count(
            x => x.ResultCode is "ERROR" or "INVALID_URL");

        int replies = all.Count(
            x => x.StatusCode.HasValue);

        var timestamp = all.Min(x => x.Timestamp);

        var summary = new ProbeSummary(
            Aggregate(all.Length, success, unknown),
            timestamp,
            timestamp,
            $"HTTPS: {success}/{all.Length} erfolgreich, " +
            $"{replies} HTTP-Antworten; " +
            string.Join(", ", all.Select(
                x => $"{x.TargetName}={x.ResultCode}")),
            replies,
            all.All(x => x.ResultCode == "TLS_ERROR"),
            all.All(x => x.ResultCode == "DNS_ERROR")
        );

        lock (_gate)
        {
            _http = Track(_http, summary, HttpAge);
        }
    }

    public void PublishQuality(
        IEnumerable<QualityMetric> metrics)
    {
        var all = metrics.ToArray();

        if (all.Length == 0)
            return;

        var state = all.Any(
            x => x.QualityStatus is "WARNING" or "CRITICAL")
                ? ProbeState.Degraded
                : all.All(x => x.QualityStatus == "GOOD")
                    ? ProbeState.Good
                    : ProbeState.Unknown;

        var timestamp = all.Min(x => x.Timestamp);

        var summary = new ProbeSummary(
            state,
            timestamp,
            timestamp,
            string.Join(", ", all.Select(x =>
                $"{x.TargetName}={x.QualityStatus} " +
                $"(Loss: {x.PacketLossPercent:F1} %, " +
                $"Avg: {x.AvgLatencyMs?.ToString("F1") ?? "N/A"} ms, " +
                $"Jitter: {x.JitterMs?.ToString("F1") ?? "N/A"} ms)"))
        );

        lock (_gate)
        {
            _quality = Track(
                _quality,
                summary,
                QualityAge
            );
        }
    }

    private static ProbeSummary Fresh(
        ProbeSummary? summary,
        bool enabled,
        DateTime now,
        double maxAgeSeconds)
    {
        if (!enabled)
        {
            return ProbeSummary.Missing(
                ProbeState.Disabled,
                "Deaktiviert");
        }

        if (summary == null ||
            summary.ObservedAt == DateTime.MinValue)
        {
            return ProbeSummary.Missing(
                ProbeState.Unknown,
                "Noch keine Messwerte");
        }

        double age =
            (now - summary.ObservedAt).TotalSeconds;

        if (age < 0 || age > maxAgeSeconds)
        {
            return ProbeSummary.Missing(
                ProbeState.Unknown,
                $"Messwerte veraltet: {age:F0} s");
        }

        return summary;
    }

    public MonitoringSnapshot Read()
    {
        bool lanEnabled = _settings.Targets.Any(
            x => x.Enabled && x.Type.Equals(
                "LAN",
                StringComparison.OrdinalIgnoreCase));

        bool wanEnabled = _settings.Targets.Any(
            x => x.Enabled && x.Type.Equals(
                "WAN",
                StringComparison.OrdinalIgnoreCase));

        bool dnsEnabled = _settings.Dns.Enabled &&
            _settings.Dns.Targets.Any(x => x.Enabled);

        bool httpEnabled = _settings.Http.Enabled &&
            _settings.Http.Targets.Any(x => x.Enabled);

        lock (_gate)
        {
            var now = DateTime.UtcNow;

            return new MonitoringSnapshot(
                Fresh(_lan, lanEnabled, now, PingAge),
                Fresh(_wan, wanEnabled, now, PingAge),
                Fresh(_dns, dnsEnabled, now, DnsAge),
                Fresh(_http, httpEnabled, now, HttpAge),
                Fresh(
                    _quality,
                    lanEnabled || wanEnabled,
                    now,
                    QualityAge)
            );
        }
    }
}