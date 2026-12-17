using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class QualityService
{
    private readonly QualitySettings _settings;
    private readonly Dictionary<string, Queue<PingResult>> _history = new();

    public QualityService(MonitoringSettings settings)
    {
        _settings = settings.Quality;
    }

    public void AddResults(IEnumerable<PingResult> results)
    {
        var cutoff = DateTime.UtcNow.AddSeconds(-_settings.WindowSeconds);

        foreach (var result in results)
        {
            string key = $"{result.TargetName}:{result.TargetAddress}";
            if (!_history.TryGetValue(key, out var queue))
            {
                queue = new Queue<PingResult>();
                _history[key] = queue;
            }
            queue.Enqueue(result);
        }

        foreach (var queue in _history.Values)
        {
            while (queue.Count > 0 && queue.Peek().Timestamp < cutoff)
                queue.Dequeue();
        }
    }

    public List<QualityMetric> CalculateMetrics()
    {
        var metrics = new List<QualityMetric>();
        var now = DateTime.UtcNow;
        var cutoff = now.AddSeconds(-_settings.WindowSeconds);

        foreach (var queue in _history.Values)
        {
            var samples = queue.Where(x => x.Timestamp >= cutoff).ToList();
            if (samples.Count == 0)
                continue;

            var successful = samples
                .Where(x => x.IsReachable && x.LatencyMs.HasValue)
                .Select(x => (double)x.LatencyMs!.Value)
                .ToList();

            int total = samples.Count;
            int failed = samples.Count(x => !x.IsReachable);

            var metric = new QualityMetric
            {
                Timestamp = now,
                WindowStart = samples[0].Timestamp,
                TargetName = samples[0].TargetName,
                TargetAddress = samples[0].TargetAddress,
                TargetType = samples[0].TargetType,
                TotalSamples = total,
                SuccessfulSamples = total - failed,
                FailedSamples = failed,
                PacketLossPercent = 100.0 * failed / total,
                MinLatencyMs = successful.Count > 0 ? successful.Min() : null,
                MaxLatencyMs = successful.Count > 0 ? successful.Max() : null,
                AvgLatencyMs = successful.Count > 0 ? successful.Average() : null,
                JitterMs = CalculateJitter(samples)
            };

            metric.QualityStatus = DetermineQuality(metric);
            metrics.Add(metric);
        }

        return metrics;
    }

    private static double? CalculateJitter(List<PingResult> samples)
    {
        var differences = new List<double>();

        for (int i = 1; i < samples.Count; i++)
        {
            var previous = samples[i - 1];
            var current = samples[i];

            if (previous.IsReachable && current.IsReachable &&
                previous.LatencyMs.HasValue && current.LatencyMs.HasValue)
            {
                differences.Add(Math.Abs((double)current.LatencyMs.Value - previous.LatencyMs.Value));
            }
        }

        return differences.Count > 0 ? differences.Average() : null;
    }

    private string DetermineQuality(QualityMetric metric)
    {
        if (metric.TotalSamples < _settings.MinimumSamples)
            return "UNKNOWN";

        if (metric.PacketLossPercent >= _settings.PacketLossCriticalPercent ||
            metric.AvgLatencyMs >= _settings.LatencyCriticalMilliseconds ||
            metric.JitterMs >= _settings.JitterCriticalMilliseconds)
            return "CRITICAL";

        if (metric.PacketLossPercent >= _settings.PacketLossWarningPercent ||
            metric.AvgLatencyMs >= _settings.LatencyWarningMilliseconds ||
            metric.JitterMs >= _settings.JitterWarningMilliseconds)
            return "WARNING";

        return "GOOD";
    }
}
