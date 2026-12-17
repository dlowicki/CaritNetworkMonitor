namespace CaritNetworkMonitor.Models;

public class Incident
{
    public long Id { get; set; }
    public string TargetName { get; set; } = "";
    public string TargetAddress { get; set; } = "";
    public string IncidentType { get; set; } = "";
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public double? DurationSeconds { get; set; }
    public string Status { get; set; } = "OPEN";
}
