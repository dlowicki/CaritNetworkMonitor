namespace CaritNetworkMonitor.Models;

public class TargetState
{
    public int ConsecutiveFailures { get; set; }
    public DateTime? FirstFailureTime { get; set; }
    public Incident? ActiveIncident { get; set; }
}
