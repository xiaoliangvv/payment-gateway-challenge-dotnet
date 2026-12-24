using System.Net.Http.Json;
using System.Text.Json;

namespace PaymentGateway.Api.Clients;

public class BankSimulatorClient : IBankClient
{
    private const string PaymentsEndpoint = "payments";

    private readonly HttpClient _httpClient;
    private readonly ILogger<BankSimulatorClient> _logger;

    public BankSimulatorClient(HttpClient httpClient, ILogger<BankSimulatorClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<BankPaymentResponse> ProcessPaymentAsync(BankPaymentRequest request, CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await _httpClient.PostAsJsonAsync(PaymentsEndpoint, request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Failed to reach the acquiring bank simulator.");
            throw new BankClientException("Failed to reach the acquiring bank simulator.", innerException: ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Request to the acquiring bank simulator timed out.");
            throw new BankClientException("Request to the acquiring bank simulator timed out.", innerException: ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Acquiring bank simulator returned non-success status code {StatusCode}.", (int)response.StatusCode);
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
                _logger.LogError(ex, "Acquiring bank simulator returned an invalid JSON response.");
                throw new BankClientException("Acquiring bank simulator returned an invalid JSON response.", response.StatusCode, ex);
            }

            if (bankResponse is null)
            {
                _logger.LogError("Acquiring bank simulator returned an empty response payload.");
                throw new BankClientException("Acquiring bank simulator returned an empty response payload.", response.StatusCode);
            }

            return bankResponse;
        }
    }
}