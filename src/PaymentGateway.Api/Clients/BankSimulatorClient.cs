using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

using PaymentGateway.Api.Observability;

namespace PaymentGateway.Api.Clients;

public class BankSimulatorClient : IBankClient
{
    private const string PaymentsEndpoint = "payments";

    private readonly HttpClient _httpClient;
    private readonly ILogger<BankSimulatorClient> _logger;
    private readonly PaymentMetrics? _metrics;

    public BankSimulatorClient(
        HttpClient httpClient,
        ILogger<BankSimulatorClient> logger,
        PaymentMetrics? metrics = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        _metrics = metrics;
    }

    public async Task<BankPaymentResponse> ProcessPaymentAsync(BankPaymentRequest request, CancellationToken cancellationToken = default)
    {
        long startTimestamp = Stopwatch.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = await _httpClient.PostAsJsonAsync(PaymentsEndpoint, request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _metrics?.RecordBankDuration(elapsedMs, "network_error");
            _logger.LogError(ex, "Failed to reach the acquiring bank simulator after {ElapsedMs:F1} ms.", elapsedMs);
            throw new BankClientException("Failed to reach the acquiring bank simulator.", innerException: ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            _metrics?.RecordBankDuration(elapsedMs, "timeout");
            _logger.LogError(ex, "Request to the acquiring bank simulator timed out after {ElapsedMs:F1} ms.", elapsedMs);
            throw new BankClientException("Request to the acquiring bank simulator timed out.", innerException: ex);
        }

        using (response)
        {
            double elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

            if (!response.IsSuccessStatusCode)
            {
                _metrics?.RecordBankDuration(elapsedMs, "http_error");
                _logger.LogWarning(
                    "Acquiring bank simulator returned non-success status code {StatusCode} in {ElapsedMs:F1} ms.",
                    (int)response.StatusCode,
                    elapsedMs);
                throw new BankClientException(
                    $"Acquiring bank simulator returned HTTP {(int)response.StatusCode}.",
                    response.StatusCode);
            }

            BankPaymentResponse? bankResponse;
            try
            {
                bankResponse = await response.Content.ReadFromJsonAsync<BankPaymentResponse>(cancellationToken: cancellationToken);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                _metrics?.RecordBankDuration(elapsedMs, "invalid_response");
                _logger.LogError(ex, "Acquiring bank simulator returned an invalid JSON response in {ElapsedMs:F1} ms.", elapsedMs);
                throw new BankClientException("Acquiring bank simulator returned an invalid JSON response.", response.StatusCode, ex);
            }

            if (bankResponse is null)
            {
                _metrics?.RecordBankDuration(elapsedMs, "invalid_response");
                _logger.LogError("Acquiring bank simulator returned an empty response payload in {ElapsedMs:F1} ms.", elapsedMs);
                throw new BankClientException("Acquiring bank simulator returned an empty response payload.", response.StatusCode);
            }

            _metrics?.RecordBankDuration(elapsedMs, "success");
            _logger.LogInformation(
                "Acquiring bank simulator responded with HTTP {StatusCode} (Authorized={Authorized}) in {ElapsedMs:F1} ms.",
                (int)response.StatusCode,
                bankResponse.Authorized,
                elapsedMs);

            return bankResponse;
        }
    }
}