namespace CaritNetworkMonitor.Models;

public class MonitorTarget
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Type { get; set; } = "";
    public bool Enabled { get; set; } = true;
}
