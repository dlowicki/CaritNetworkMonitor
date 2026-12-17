namespace CaritNetworkMonitor.Models;

public class HttpTarget
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public int ExpectedStatusCode { get; set; } = 200;
    public bool Enabled { get; set; } = true;
}
