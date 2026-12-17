namespace CaritNetworkMonitor.Models;

public class MonitoringSettings
{
    public int IntervalSeconds { get; set; } = 1;
    public int TimeoutMilliseconds { get; set; } = 1000;
    public int FailureThreshold { get; set; } = 3;
    public int LatencyWarningMilliseconds { get; set; } = 100;
    public QualitySettings Quality { get; set; } = new();
    public DnsSettings Dns { get; set; } = new();
    public DiagnosisSettings Diagnosis { get; set; } = new();
    public HttpSettings Http { get; set; } = new();
    public List<MonitorTarget> Targets { get; set; } = new();
}
