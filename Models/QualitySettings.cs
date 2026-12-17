namespace CaritNetworkMonitor.Models;

public class QualitySettings
{
    public int WindowSeconds { get; set; } = 60;
    public int ReportIntervalSeconds { get; set; } = 10;
    public int MinimumSamples { get; set; } = 6;
    public double PacketLossWarningPercent { get; set; } = 2;
    public double PacketLossCriticalPercent { get; set; } = 10;
    public double LatencyWarningMilliseconds { get; set; } = 100;
    public double LatencyCriticalMilliseconds { get; set; } = 250;
    public double JitterWarningMilliseconds { get; set; } = 20;
    public double JitterCriticalMilliseconds { get; set; } = 50;
}
