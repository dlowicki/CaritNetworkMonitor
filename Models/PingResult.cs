namespace CaritNetworkMonitor.Models;

public class PingResult
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string TargetName { get; set; } = "";
    public string TargetAddress { get; set; } = "";
    public string TargetType { get; set; } = "";
    public bool IsReachable { get; set; }
    public long? LatencyMs { get; set; }
    public string Status { get; set; } = "";
    public string? ErrorMessage { get; set; }
}
