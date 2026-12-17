namespace CaritNetworkMonitor.Models;

public class DnsResult
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string TargetName { get; set; } = "";
    public string DnsServer { get; set; } = "";
    public string Query { get; set; } = "";
    public bool IsSuccessful { get; set; }
    public long ResponseTimeMs { get; set; }
    public string ResponseCode { get; set; } = "";
    public string? ResolvedAddresses { get; set; }
    public string? ErrorMessage { get; set; }
}
