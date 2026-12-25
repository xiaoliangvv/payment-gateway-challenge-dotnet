using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Controllers;
using PaymentGateway.Api.Middleware;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Observability;
using PaymentGateway.Api.Repositories;

namespace PaymentGateway.Api.Tests.Controllers;

public class PaymentsControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class FakeBankClient : IBankClient
    {
        public int CallCount { get; private set; }

        public Task<BankPaymentResponse> ProcessPaymentAsync(BankPaymentRequest request, CancellationToken cancellationToken = default)
        {
            CallCount++;
            char lastDigit = request.CardNumber[^1];

            if (lastDigit == '0')
            {
                throw new BankClientException("Bank simulator unavailable.", HttpStatusCode.ServiceUnavailable);
            }

            bool isOdd = (lastDigit - '0') % 2 != 0;
            return Task.FromResult(new BankPaymentResponse
            {
                Authorized = isOdd,
                AuthorizationCode = isOdd ? Guid.NewGuid().ToString() : string.Empty
            });
        }
    }

    private static WebApplicationFactory<PaymentsController> CreateFactory(
        PaymentsRepository? repository = null,
        FakeBankClient? bankClient = null)
    {
        PaymentsRepository repo = repository ?? new PaymentsRepository();
        FakeBankClient bank = bankClient ?? new FakeBankClient();

        return new WebApplicationFactory<PaymentsController>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IPaymentsRepository>();
                    services.AddSingleton<IPaymentsRepository>(repo);

                    services.RemoveAll<IBankClient>();
                    services.AddSingleton<IBankClient>(bank);
                });
            });
    }

    [Fact]
    public async Task RetrievesAPaymentSuccessfully()
    {
        Payment payment = new(
            Id: Guid.NewGuid(),
            Status: PaymentStatus.Authorized,
            CardNumberLastFour: "0015",
            ExpiryMonth: 10,
            ExpiryYear: 2028,
            Currency: "GBP",
            Amount: 1050);

        PaymentsRepository paymentsRepository = new();
        paymentsRepository.Add(payment);

        using WebApplicationFactory<PaymentsController> factory = CreateFactory(repository: paymentsRepository);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync($"/api/Payments/{payment.Id}");
        GetPaymentResponse? paymentResponse = await response.Content.ReadFromJsonAsync<GetPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(paymentResponse);
        Assert.Equal(payment.Id, paymentResponse!.Id);
        Assert.Equal(PaymentStatus.Authorized, paymentResponse.Status);
        Assert.Equal("0015", paymentResponse.CardNumberLastFour);
        Assert.Equal(payment.Amount, paymentResponse.Amount);
        Assert.Equal(payment.Currency, paymentResponse.Currency);
    }

    [Fact]
    public async Task Returns404IfPaymentNotFound()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync($"/api/Payments/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ProcessPayment_Authorized_Returns200AndCanBeRetrieved()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343240017",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "GBP",
            Amount = 1050,
            Cvv = "123"
        };

        HttpResponseMessage postResponse = await client.PostAsJsonAsync("/api/Payments", request);
        string rawJson = await postResponse.Content.ReadAsStringAsync();
        PostPaymentResponse? created = JsonSerializer.Deserialize<PostPaymentResponse>(rawJson, JsonOptions);

        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);
        Assert.Contains("\"Authorized\"", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain(request.CardNumber, rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"cvv\"", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(created);
        Assert.Equal(PaymentStatus.Authorized, created!.Status);
        Assert.Equal("0017", created.CardNumberLastFour);
        Assert.Equal(1050, created.Amount);

        HttpResponseMessage getResponse = await client.GetAsync($"/api/Payments/{created.Id}");
        string rawGetJson = await getResponse.Content.ReadAsStringAsync();
        GetPaymentResponse? retrieved = JsonSerializer.Deserialize<GetPaymentResponse>(rawGetJson, JsonOptions);

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.DoesNotContain(request.CardNumber, rawGetJson, StringComparison.Ordinal);
        Assert.DoesNotContain("\"cvv\"", rawGetJson, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(retrieved);
        Assert.Equal(created.Id, retrieved!.Id);
        Assert.Equal(PaymentStatus.Authorized, retrieved.Status);
        Assert.Equal("0017", retrieved.CardNumberLastFour);
    }

    [Fact]
    public async Task ProcessPayment_Declined_Returns200WithDeclinedStatus()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248878",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "USD",
            Amount = 500,
            Cvv = "0456"
        };

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/Payments", request);
        PostPaymentResponse? result = await response.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(PaymentStatus.Declined, result!.Status);
        Assert.Equal("8878", result.CardNumberLastFour);
    }

    [Fact]
    public async Task ProcessPayment_InvalidRequest_Returns400RejectedWithoutCallingBank()
    {
        FakeBankClient bankClient = new();
        using WebApplicationFactory<PaymentsController> factory = CreateFactory(bankClient: bankClient);
        using HttpClient client = factory.CreateClient();

        PostPaymentRequest request = new()
        {
            CardNumber = "123",
            ExpiryMonth = 13,
            ExpiryYear = 2020,
            Currency = "JPY",
            Amount = 0,
            Cvv = "1"
        };

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/Payments", request);
        RejectedPaymentResponse? result = await response.Content.ReadFromJsonAsync<RejectedPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(PaymentStatus.Rejected, result!.Status);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task ProcessPayment_BankUnavailable_Returns502ProblemDetails()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248870",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "EUR",
            Amount = 100,
            Cvv = "123"
        };

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/Payments", request);
        string rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument doc = JsonDocument.Parse(rawJson);
        Assert.Equal(502, doc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Bad Gateway", doc.RootElement.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("""{"cardNumber":"2222405343248877","expiryMonth":12,"expiryYear":2028,"currency":"GBP","amount":"not-a-number","cvv":"123"}""")]
    [InlineData("""{"cardNumber":"2222405343248877","expiryMonth":12,"expiryYear":2028,"currency":"GBP","amount":"100","cvv":"123"}""")]
    [InlineData("""{"cardNumber":"2222405343248877","expiryMonth":12,"expiryYear":2028,"currency":"GBP","amount":10.5,"cvv":"123"}""")]
    public async Task ProcessPayment_InvalidNumericJson_Returns400Rejected(string payload)
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        using StringContent content = new(payload, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("/api/Payments", content);
        RejectedPaymentResponse? result = await response.Content.ReadFromJsonAsync<RejectedPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(PaymentStatus.Rejected, result!.Status);
        Assert.NotEmpty(result.Errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{invalid-json")]
    public async Task ProcessPayment_MalformedOrEmptyJson_Returns400RejectedWithoutCallingBank(string payload)
    {
        FakeBankClient bankClient = new();
        using WebApplicationFactory<PaymentsController> factory = CreateFactory(bankClient: bankClient);
        using HttpClient client = factory.CreateClient();

        using StringContent content = new(payload, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("/api/Payments", content);
        RejectedPaymentResponse? result = await response.Content.ReadFromJsonAsync<RejectedPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal(PaymentStatus.Rejected, result!.Status);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task SwaggerDocument_ContainsValidPostPaymentRequestExample()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/swagger/v1/swagger.json");
        string json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement example = doc.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("PostPaymentRequest")
            .GetProperty("example");

        Assert.Equal("2222405343248877", example.GetProperty("cardNumber").GetString());
        Assert.Equal(12, example.GetProperty("expiryMonth").GetInt32());
        Assert.True(example.GetProperty("expiryYear").GetInt32() > DateTime.UtcNow.Year);
        Assert.Equal("GBP", example.GetProperty("currency").GetString());
        Assert.Equal(1050, example.GetProperty("amount").GetInt32());
        Assert.Equal("123", example.GetProperty("cvv").GetString());
    }

    [Fact]
    public async Task HealthEndpoint_Returns200Healthy()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task ProcessPayment_RecordsPaymentProcessedMetric()
    {
        List<(long Value, string? Outcome)> recorded = [];

        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == PaymentMetrics.MeterName && instrument.Name == "payments.processed")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, measurement, tags, _) =>
        {
            string? outcome = null;
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Key == "outcome")
                {
                    outcome = tag.Value?.ToString();
                }
            }

            recorded.Add((measurement, outcome));
        });
        listener.Start();

        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        PostPaymentRequest request = new()
        {
            CardNumber = "2222405343248877",
            ExpiryMonth = 12,
            ExpiryYear = DateTime.UtcNow.Year + 2,
            Currency = "GBP",
            Amount = 1050,
            Cvv = "123"
        };

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/Payments", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(recorded, m => m.Value == 1 && m.Outcome == "authorized");
    }

    [Fact]
    public async Task CorrelationIdHeader_WhenProvided_IsEchoedInResponse()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        using HttpRequestMessage request = new(HttpMethod.Get, "/health");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "demo-req-123");

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out IEnumerable<string>? values));
        Assert.Equal("demo-req-123", Assert.Single(values!));
    }

    [Fact]
    public async Task CorrelationIdHeader_WhenOmitted_IsGeneratedInResponse()
    {
        using WebApplicationFactory<PaymentsController> factory = CreateFactory();
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out IEnumerable<string>? values));
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(values!)));
    }

    [Theory]
    [InlineData("BankSimulator:BaseUrl", "not-a-valid-uri")]
    [InlineData("BankSimulator:TimeoutSeconds", "0")]
    public void Startup_WithInvalidBankSimulatorOptions_FailsFast(string key, string invalidValue)
    {
        using WebApplicationFactory<PaymentsController> factory = new WebApplicationFactory<PaymentsController>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting(key, invalidValue);
            });

        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }
}