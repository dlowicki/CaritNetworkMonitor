namespace CaritNetworkMonitor.Models;

public class DiagnosisSettings
{
    public bool Enabled { get; set; } = true;

    public int IntervalSeconds { get; set; } = 5;

    public int ConfirmationSeconds { get; set; } = 5;
}