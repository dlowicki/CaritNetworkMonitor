namespace CaritNetworkMonitor.Models;

public class HttpResult
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string TargetName { get; set; } = "";
    public string Url { get; set; } = "";
    public string? FinalUrl { get; set; }
    public bool IsSuccessful { get; set; }
    public long ResponseTimeMs { get; set; }
    public int? StatusCode { get; set; }
    public int ExpectedStatusCode { get; set; }
    public string ResultCode { get; set; } = "";
    public string? ErrorMessage { get; set; }
}
