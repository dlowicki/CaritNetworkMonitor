using System.Diagnostics;
using System.Net;
using System.Net.Http;
using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class HttpService : IDisposable
{
    private readonly HttpClient _client;

    public HttpService()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All
        };

        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("CaritNetworkMonitor/0.6.2");
    }

    public async Task<HttpResult> CheckAsync(
        HttpTarget target,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var result = new HttpResult
        {
            Timestamp = DateTime.UtcNow,
            TargetName = target.Name,
            Url = target.Url,
            ExpectedStatusCode = target.ExpectedStatusCode
        };

        var stopwatch = Stopwatch.StartNew();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMilliseconds);

        try
        {
            if (!Uri.TryCreate(target.Url, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps)
            {
                result.ResultCode = "INVALID_URL";
                result.ErrorMessage = "Ungültige HTTPS-Adresse.";
                return result;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await _client.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);

            result.StatusCode = (int)response.StatusCode;
            result.FinalUrl = response.RequestMessage?.RequestUri?.ToString();
            result.IsSuccessful = result.StatusCode == target.ExpectedStatusCode;
            result.ResultCode = result.IsSuccessful ? "SUCCESS" : "HTTP_STATUS_ERROR";

            if (!result.IsSuccessful)
            {
                result.ErrorMessage = $"Erwarteter HTTP-Status: {target.ExpectedStatusCode}, empfangen: {result.StatusCode}";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            result.IsSuccessful = false;
            result.ResultCode = "TIMEOUT";
            result.ErrorMessage = "HTTPS-Zeitlimit überschritten.";
        }
        catch (HttpRequestException ex)
        {
            result.IsSuccessful = false;
            result.ResultCode = ex.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "DNS_ERROR",
                HttpRequestError.ConnectionError => "CONNECTION_ERROR",
                HttpRequestError.SecureConnectionError => "TLS_ERROR",
                HttpRequestError.HttpProtocolError => "PROTOCOL_ERROR",
                HttpRequestError.ProxyTunnelError => "PROXY_ERROR",
                HttpRequestError.InvalidResponse => "INVALID_RESPONSE",
                HttpRequestError.ResponseEnded => "RESPONSE_ENDED",
                _ => "HTTP_ERROR"
            };
            result.ErrorMessage = ex.GetBaseException().Message;
        }
        catch (Exception ex)
        {
            result.IsSuccessful = false;
            result.ResultCode = "ERROR";
            result.ErrorMessage = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
            result.ResponseTimeMs = stopwatch.ElapsedMilliseconds;
        }
        return result;
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
