using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Mvc;

using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Tests.E2E;

[Trait("Category", "E2E")]
public class PaymentGatewayE2ETests : IClassFixture<PaymentGatewayE2ETests.LiveApiFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public PaymentGatewayE2ETests(LiveApiFixture fixture)
    {
        _client = fixture.Client;
    }

    [Fact]
    public async Task ProcessAndRetrievePayment_WhenBankAuthorizes_ReturnsAuthorizedAndPersistsMaskedCard()
    {
        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248877",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "GBP",
            Amount = 1050,
            Cvv = "123"
        };

        HttpResponseMessage postResponse = await _client.PostAsJsonAsync("/api/Payments", request);
        string rawPostBody = await postResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);
        Assert.DoesNotContain(request.CardNumber, rawPostBody);
        Assert.DoesNotContain($"\"{request.Cvv}\"", rawPostBody);

        PostPaymentResponse? created = JsonSerializer.Deserialize<PostPaymentResponse>(rawPostBody, JsonOptions);
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created!.Id);
        Assert.Equal(PaymentStatus.Authorized, created.Status);
        Assert.Equal("8877", created.CardNumberLastFour);
        Assert.Equal(request.ExpiryMonth, created.ExpiryMonth);
        Assert.Equal(request.ExpiryYear, created.ExpiryYear);
        Assert.Equal(request.Currency, created.Currency);
        Assert.Equal(request.Amount, created.Amount);

        HttpResponseMessage getResponse = await _client.GetAsync($"/api/Payments/{created.Id}");
        string rawGetBody = await getResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.DoesNotContain(request.CardNumber, rawGetBody);

        GetPaymentResponse? retrieved = JsonSerializer.Deserialize<GetPaymentResponse>(rawGetBody, JsonOptions);
        Assert.NotNull(retrieved);
        Assert.Equal(created.Id, retrieved!.Id);
        Assert.Equal(PaymentStatus.Authorized, retrieved.Status);
        Assert.Equal("8877", retrieved.CardNumberLastFour);
        Assert.Equal(request.ExpiryMonth, retrieved.ExpiryMonth);
        Assert.Equal(request.ExpiryYear, retrieved.ExpiryYear);
        Assert.Equal(request.Currency, retrieved.Currency);
        Assert.Equal(request.Amount, retrieved.Amount);
    }

    [Fact]
    public async Task ProcessAndRetrievePayment_WhenBankDeclines_ReturnsDeclinedAndPersistsMaskedCard()
    {
        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248878",
            ExpiryMonth = 11,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "USD",
            Amount = 500,
            Cvv = "456"
        };

        HttpResponseMessage postResponse = await _client.PostAsJsonAsync("/api/Payments", request);
        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);

        PostPaymentResponse? created = await postResponse.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(PaymentStatus.Declined, created!.Status);
        Assert.Equal("8878", created.CardNumberLastFour);

        HttpResponseMessage getResponse = await _client.GetAsync($"/api/Payments/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        GetPaymentResponse? retrieved = await getResponse.Content.ReadFromJsonAsync<GetPaymentResponse>(JsonOptions);
        Assert.NotNull(retrieved);
        Assert.Equal(created.Id, retrieved!.Id);
        Assert.Equal(PaymentStatus.Declined, retrieved.Status);
        Assert.Equal("8878", retrieved.CardNumberLastFour);
    }

    [Fact]
    public async Task ProcessPayment_WhenBankReturns503_ReturnsBadGatewayProblemDetails()
    {
        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248870",
            ExpiryMonth = 10,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "EUR",
            Amount = 250,
            Cvv = "789"
        };

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/Payments", request);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.BadGateway, problem!.Status);
        Assert.Equal("Acquiring bank error", problem.Title);
    }

    [Fact]
    public async Task ProcessPayment_WhenRequestIsInvalid_ReturnsBadRequestRejected()
    {
        PostPaymentRequest request = new()
        {
            CardNumber = "123",
            ExpiryMonth = 13,
            ExpiryYear = 2020,
            Currency = "JPY",
            Amount = 0,
            Cvv = "1"
        };

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/Payments", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        RejectedPaymentResponse? rejected = await response.Content.ReadFromJsonAsync<RejectedPaymentResponse>(JsonOptions);
        Assert.NotNull(rejected);
        Assert.Equal(PaymentStatus.Rejected, rejected!.Status);
        Assert.NotEmpty(rejected.Errors);
    }

    public sealed class LiveApiFixture : IAsyncLifetime
    {
        private readonly Uri _baseUri = new(
            Environment.GetEnvironmentVariable("PaymentGateway__BaseUrl") ?? "http://localhost:5067/");

        private HttpClient? _client;

        public HttpClient Client =>
            _client ?? throw new InvalidOperationException("Fixture has not been initialized.");

        public async Task InitializeAsync()
        {
            HttpClient client = new()
            {
                BaseAddress = _baseUri,
                Timeout = TimeSpan.FromSeconds(10)
            };

            try
            {
                using HttpResponseMessage _ = await client.GetAsync($"/api/Payments/{Guid.Empty}");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                client.Dispose();
                throw new InvalidOperationException(
                    $"Payment Gateway API is not reachable at '{_baseUri}'. Start the bank simulator ('docker compose up -d') and the API ('dotnet run --project src/PaymentGateway.Api') before running E2E tests, or set 'PaymentGateway__BaseUrl'.",
                    ex);
            }

            _client = client;
        }

        public Task DisposeAsync()
        {
            _client?.Dispose();
            return Task.CompletedTask;
        }
    }
}