namespace CaritNetworkMonitor.Models;

public class QualityMetric
{
    public DateTime Timestamp { get; set; }
    public DateTime WindowStart { get; set; }
    public string TargetName { get; set; } = "";
    public string TargetAddress { get; set; } = "";
    public string TargetType { get; set; } = "";
    public int TotalSamples { get; set; }
    public int SuccessfulSamples { get; set; }
    public int FailedSamples { get; set; }
    public double PacketLossPercent { get; set; }
    public double? MinLatencyMs { get; set; }
    public double? MaxLatencyMs { get; set; }
    public double? AvgLatencyMs { get; set; }
    public double? JitterMs { get; set; }
    public string QualityStatus { get; set; } = "UNKNOWN";
}
