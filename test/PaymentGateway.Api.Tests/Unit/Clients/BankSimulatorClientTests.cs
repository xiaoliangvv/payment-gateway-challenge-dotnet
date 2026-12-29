using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging.Abstractions;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Observability;

namespace PaymentGateway.Api.Tests.Unit.Clients;

[Trait("Category", "Unit")]
public class BankSimulatorClientTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _handler(request, cancellationToken);
        }
    }

    private static BankPaymentRequest CreateRequest()
    {
        return new BankPaymentRequest
        {
            CardNumber = "2222405343248877",
            ExpiryDate = "04/2028",
            Currency = "GBP",
            Amount = 100,
            Cvv = "123"
        };
    }

    [Fact]
    public async Task ProcessPaymentAsync_AuthorizedResponse_SendsExpectedPayloadAndParsesResult()
    {
        string? capturedBody = null;
        Uri? capturedUri = null;
        HttpMethod? capturedMethod = null;

        StubHttpMessageHandler handler = new(async (req, ct) =>
        {
            capturedMethod = req.Method;
            capturedUri = req.RequestUri;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"authorized":true,"authorization_code":"0bb07405-6d44-4b50-a14f-7ae0beff13ad"}""",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        BankPaymentResponse response = await client.ProcessPaymentAsync(CreateRequest());

        Assert.Equal(HttpMethod.Post, capturedMethod);
        Assert.Equal(new Uri("http://localhost:8080/payments"), capturedUri);
        Assert.NotNull(capturedBody);

        using JsonDocument doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("2222405343248877", doc.RootElement.GetProperty("card_number").GetString());
        Assert.Equal("04/2028", doc.RootElement.GetProperty("expiry_date").GetString());
        Assert.Equal("GBP", doc.RootElement.GetProperty("currency").GetString());
        Assert.Equal(100, doc.RootElement.GetProperty("amount").GetInt32());
        Assert.Equal("123", doc.RootElement.GetProperty("cvv").GetString());

        Assert.True(response.Authorized);
        Assert.Equal("0bb07405-6d44-4b50-a14f-7ae0beff13ad", response.AuthorizationCode);
    }

    [Fact]
    public async Task ProcessPaymentAsync_ServiceUnavailable_ThrowsBankClientException()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        BankClientException ex = await Assert.ThrowsAsync<BankClientException>(
            () => client.ProcessPaymentAsync(CreateRequest()));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
    }

    [Fact]
    public async Task ProcessPaymentAsync_BadRequest_ThrowsBankClientExceptionWithStatusCode()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        BankClientException ex = await Assert.ThrowsAsync<BankClientException>(
            () => client.ProcessPaymentAsync(CreateRequest()));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task ProcessPaymentAsync_Timeout_ThrowsBankClientException()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            throw new TaskCanceledException("The request timed out."));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        BankClientException ex = await Assert.ThrowsAsync<BankClientException>(
            () => client.ProcessPaymentAsync(CreateRequest()));

        Assert.Contains("timed out", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProcessPaymentAsync_CallerCancellation_PropagatesOperationCanceledException()
    {
        using CancellationTokenSource cts = new();
        cts.Cancel();

        StubHttpMessageHandler handler = new((_, ct) =>
            Task.FromCanceled<HttpResponseMessage>(ct));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ProcessPaymentAsync(CreateRequest(), cts.Token));
    }

    [Fact]
    public async Task ProcessPaymentAsync_NetworkFailure_ThrowsBankClientException()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            throw new HttpRequestException("Connection refused"));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        await Assert.ThrowsAsync<BankClientException>(() => client.ProcessPaymentAsync(CreateRequest()));
    }

    [Fact]
    public async Task ProcessPaymentAsync_EmptyJsonObject_ThrowsBankClientException()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            }));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        await Assert.ThrowsAsync<BankClientException>(() => client.ProcessPaymentAsync(CreateRequest()));
    }

    [Fact]
    public async Task ProcessPaymentAsync_InvalidJson_ThrowsBankClientException()
    {
        StubHttpMessageHandler handler = new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-json", Encoding.UTF8, "application/json")
            }));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance);

        await Assert.ThrowsAsync<BankClientException>(() => client.ProcessPaymentAsync(CreateRequest()));
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            Meter meter = new(options);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (Meter meter in _meters)
            {
                meter.Dispose();
            }
        }
    }

    [Fact]
    public async Task ProcessPaymentAsync_Success_RecordsBankDurationMetric()
    {
        List<(double DurationMs, string? Result)> recorded = [];

        using TestMeterFactory meterFactory = new();
        PaymentMetrics metrics = new(meterFactory);

        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == PaymentMetrics.MeterName && instrument.Name == "bank.request.duration")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((instrument, measurement, tags, _) =>
        {
            string? result = null;
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Key == "result")
                {
                    result = tag.Value?.ToString();
                }
            }

            recorded.Add((measurement, result));
        });
        listener.Start();

        StubHttpMessageHandler handler = new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"authorized":true,"authorization_code":"abc"}""",
                    Encoding.UTF8,
                    "application/json")
            }));

        using HttpClient httpClient = new(handler) { BaseAddress = new Uri("http://localhost:8080/") };
        BankSimulatorClient client = new(httpClient, NullLogger<BankSimulatorClient>.Instance, metrics);

        await client.ProcessPaymentAsync(CreateRequest());

        Assert.Contains(recorded, m => m.DurationMs >= 0 && m.Result == "success");
    }
}