namespace CaritNetworkMonitor.Models;

public enum ProbeState
{
    Unknown,
    Disabled,
    Good,
    Partial,
    Down,
    Degraded
}

public sealed record ProbeSummary(
    ProbeState State,
    DateTime ObservedAt,
    DateTime ChangedAt,
    string Details,
    int HttpReplies = 0,
    bool AllTlsErrors = false,
    bool AllDnsErrors = false)
{
    public static ProbeSummary Missing(
        ProbeState state,
        string details)
    {
        return new(
            state,
            DateTime.MinValue,
            DateTime.MinValue,
            details
        );
    }
}

public sealed record MonitoringSnapshot(
    ProbeSummary Lan,
    ProbeSummary Wan,
    ProbeSummary Dns,
    ProbeSummary Http,
    ProbeSummary Quality
);

public sealed record DiagnosisResult(
    string Code,
    string Description,
    string Evidence
);