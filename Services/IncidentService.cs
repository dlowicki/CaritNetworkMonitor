using CaritNetworkMonitor.Database;
using CaritNetworkMonitor.Helpers;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class IncidentService
{
    private readonly DatabaseService _databaseService;
    private readonly MonitoringSettings _settings;
    private readonly Dictionary<string, TargetState> _states = new();

    public IncidentService(DatabaseService databaseService, MonitoringSettings settings)
    {
        _databaseService = databaseService;
        _settings = settings;
    }

    public void ProcessResults(IEnumerable<PingResult> results)
    {
        var measurements = results.ToList();

        foreach (var result in measurements)
        {
            ProcessState(
                $"TARGET:{result.TargetName}:{result.TargetAddress}",
                result.TargetName,
                result.TargetAddress,
                "TARGET_DOWN",
                result.IsReachable,
                result.Timestamp);
        }

        ProcessNetworkState(measurements);
    }

    private void ProcessState(
        string key, string targetName, string targetAddress,
        string incidentType, bool isReachable, DateTime timestamp)
    {
        if (!_states.TryGetValue(key, out var state))
        {
            state = new TargetState();
            _states[key] = state;
        }

        if (!isReachable)
        {
            HandleFailure(state, targetName, targetAddress, incidentType, timestamp);
        }
        else
        {
            HandleRecovery(state, timestamp);
        }
    }

    private void HandleFailure(
        TargetState state, string targetName,
        string targetAddress, string incidentType, DateTime timestamp)
    {
        state.ConsecutiveFailures++;
        state.FirstFailureTime ??= timestamp;

        if (state.ActiveIncident != null)
            return;

        if (state.ConsecutiveFailures < Math.Max(1, _settings.FailureThreshold))
            return;

        var incident = new Incident
        {
            TargetName = targetName,
            TargetAddress = targetAddress,
            IncidentType = incidentType,
            StartTime = state.FirstFailureTime.Value,
            Status = "OPEN"
        };

        incident.Id = _databaseService.CreateIncident(incident);
        state.ActiveIncident = incident;

        ConsoleHelper.Error(
            $"STÖRUNG ERKANNT | {incidentType} | {targetName} | ID: {incident.Id}");
        ConsoleHelper.Warning(
            $"Ausfallbeginn: {incident.StartTime.ToLocalTime():dd.MM.yyyy HH:mm:ss}");
    }

    private void HandleRecovery(TargetState state, DateTime timestamp)
    {
        if (state.ActiveIncident != null)
        {
            var incident = state.ActiveIncident;
            incident.EndTime = timestamp;
            incident.DurationSeconds = Math.Max(0, (timestamp - incident.StartTime).TotalSeconds);
            incident.Status = "CLOSED";

            _databaseService.CloseIncident(incident);
            ConsoleHelper.Success(
                $"STÖRUNG BEHOBEN | {incident.IncidentType} | {incident.TargetName} | " +
                $"Dauer: {incident.DurationSeconds:F1} Sek.");
            state.ActiveIncident = null;
        }
        state.ConsecutiveFailures = 0;
        state.FirstFailureTime = null;
    }

    private void ProcessNetworkState(List<PingResult> results)
    {
        if (results.Count == 0)
            return;

        var lanTargets = results
            .Where(x => x.TargetType.Equals("LAN", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var wanTargets = results
            .Where(x => x.TargetType.Equals("WAN", StringComparison.OrdinalIgnoreCase))
            .ToList();

        bool hasLan = lanTargets.Count > 0;
        bool hasWan = wanTargets.Count > 0;
        bool lanDown = hasLan && lanTargets.All(x => !x.IsReachable);
        bool wanDown = hasWan && wanTargets.All(x => !x.IsReachable);
        bool lanReachable = lanTargets.Any(x => x.IsReachable);
        bool networkDown = lanDown && wanDown;
        bool internetDown = wanDown && lanReachable;
        var timestamp = results.Min(x => x.Timestamp);

        ProcessState("GROUP:LAN", "Lokales Netzwerk", "LAN", "LAN_DOWN", !lanDown, timestamp);
        ProcessState("GROUP:WAN", "Internetverbindung", "WAN", "WAN_DOWN", !internetDown, timestamp);
        ProcessState("GROUP:NETWORK", "Gesamtes Netzwerk", "LAN/WAN", "NETWORK_DOWN", !networkDown, timestamp);
    }
}
