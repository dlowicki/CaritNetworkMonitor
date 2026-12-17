using System.Diagnostics;
using System.Net;
using DnsClient;
using DnsClient.Protocol;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class DnsService
{
    public async Task<DnsResult> CheckAsync(
        DnsTarget target,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var result = new DnsResult
        {
            Timestamp = DateTime.UtcNow,
            TargetName = target.Name,
            DnsServer = string.IsNullOrWhiteSpace(target.Server) ? "SYSTEM" : target.Server,
            Query = target.Query
        };

        var stopwatch = Stopwatch.StartNew();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMilliseconds);

        try
        {
            LookupClientOptions options;
            if (string.IsNullOrWhiteSpace(target.Server))
                options = new LookupClientOptions();
            else
                options = new LookupClientOptions(IPAddress.Parse(target.Server));

            options.UseCache = false;
            options.Retries = 0;
            options.Timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds);
            options.ThrowDnsErrors = false;

            var client = new LookupClient(options);
            var response = await client.QueryAsync(target.Query, QueryType.A, cancellationToken: timeoutCts.Token);

            result.ResponseCode = response.Header.ResponseCode.ToString();

            var addresses = response.Answers
                .ARecords()
                .Select(record => record.Address.ToString())
                .Distinct()
                .ToList();

            result.ResolvedAddresses = addresses.Count > 0 ? string.Join(", ", addresses) : null;

            // Antwortcode 0 = NoError; numerischer Vergleich wie im Büro korrigiert.
            result.IsSuccessful = (int)response.Header.ResponseCode == 0 && addresses.Count > 0;

            if (!result.IsSuccessful)
            {
                result.ErrorMessage = $"Keine erfolgreiche IPv4-Namensauflösung. DNS-Code: {result.ResponseCode}";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            result.IsSuccessful = false;
            result.ResponseCode = "TIMEOUT";
            result.ErrorMessage = "DNS-Zeitlimit überschritten.";
        }
        catch (Exception ex)
        {
            result.IsSuccessful = false;
            result.ResponseCode = timeoutCts.IsCancellationRequested ? "TIMEOUT" : "ERROR";
            result.ErrorMessage = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
            result.ResponseTimeMs = stopwatch.ElapsedMilliseconds;
        }

        return result;
    }
}
