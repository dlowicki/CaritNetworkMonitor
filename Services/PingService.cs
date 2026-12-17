using System.Net.NetworkInformation;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class PingService
{
    public async Task<PingResult> CheckAsync(
        MonitorTarget target,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var result = new PingResult
        {
            Timestamp = DateTime.UtcNow,
            TargetName = target.Name,
            TargetAddress = target.Address,
            TargetType = target.Type
        };

        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(
                target.Address,
                TimeSpan.FromMilliseconds(timeoutMilliseconds),
                cancellationToken: cancellationToken
            );
            result.IsReachable = reply.Status == IPStatus.Success;
            result.LatencyMs = result.IsReachable ? reply.RoundtripTime : null;
            result.Status = reply.Status.ToString();
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            result.IsReachable = false;
            result.LatencyMs = null;
            result.Status = "Error";
            result.ErrorMessage = ex.Message;
        }

        return result;
    }
}
