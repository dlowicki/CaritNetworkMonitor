namespace CaritNetworkMonitor.Models;

public class DnsTarget
{
    public string Name { get; set; } = "";
    public string Server { get; set; } = "";
    public string Query { get; set; } = "";
    public bool Enabled { get; set; } = true;
}
