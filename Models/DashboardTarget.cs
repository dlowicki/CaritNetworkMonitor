namespace CaritNetworkMonitor.Models;

public sealed record DashboardTarget(
    string Name,
    string Address,
    string Type,
    string Status,
    double? ResponseTimeMs,
    DateTime? Timestamp,
    string? Details
);