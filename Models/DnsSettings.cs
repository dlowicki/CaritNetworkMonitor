namespace CaritNetworkMonitor.Models;

public class DnsSettings
{
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 10;
    public int TimeoutMilliseconds { get; set; } = 3000;
    public List<DnsTarget> Targets { get; set; } = new();
}
