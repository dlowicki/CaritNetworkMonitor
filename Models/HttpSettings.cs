namespace CaritNetworkMonitor.Models;

public class HttpSettings
{
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 30;
    public int TimeoutMilliseconds { get; set; } = 5000;
    public List<HttpTarget> Targets { get; set; } = new();
}
