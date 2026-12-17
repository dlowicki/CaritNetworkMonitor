namespace CaritNetworkMonitor.Models;

public sealed class RetentionSettings
{
    public bool Enabled { get; set; } = false;

    public bool DryRun { get; set; } = true;

    public int IntervalHours { get; set; } = 24;

    public int InitialDelaySeconds { get; set; } = 30;

    public int BatchSize { get; set; } = 2000;

    public int MaxBatchesPerTable { get; set; } = 500;

    public int PingRetentionDays { get; set; } = 30;

    public int DnsRetentionDays { get; set; } = 90;

    public int HttpRetentionDays { get; set; } = 90;

    public int QualityRetentionDays { get; set; } = 365;

    public int IncidentRetentionDays { get; set; } = 365;

    public int DiagnosisRetentionDays { get; set; } = 365;
}