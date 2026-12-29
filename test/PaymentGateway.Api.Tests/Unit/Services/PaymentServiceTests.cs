using System.Net;

using Microsoft.Extensions.Logging.Abstractions;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Repositories;
using PaymentGateway.Api.Services;
using PaymentGateway.Api.Tests.TestHelpers;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Tests.Unit.Services;

[Trait("Category", "Unit")]
public class PaymentServiceTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
    private sealed class StubBankClient : IBankClient
    {
        private readonly Func<BankPaymentRequest, Task<BankPaymentResponse>> _handler;

        public int CallCount { get; private set; }
        public BankPaymentRequest? LastRequest { get; private set; }

        public StubBankClient(Func<BankPaymentRequest, Task<BankPaymentResponse>> handler)
        {
            _handler = handler;
        }

        public Task<BankPaymentResponse> ProcessPaymentAsync(BankPaymentRequest request, CancellationToken cancellationToken = default)
        {
            CallCount++;
            LastRequest = request;
            return _handler(request);
        }
    }

    private sealed class SpyPaymentsRepository : IPaymentsRepository
    {
        private readonly PaymentsRepository _inner = new();

        public int AddCount { get; private set; }

        public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            AddCount++;
            return _inner.AddAsync(payment, cancellationToken);
        }

        public Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _inner.GetAsync(id, cancellationToken);
        }
    }

    private static PostPaymentRequest CreateValidRequest(string cardNumber = "2222405343240015", int expiryMonth = 4)
    {
        return new PostPaymentRequest
        {
            CardNumber = cardNumber,
            ExpiryMonth = expiryMonth,
            ExpiryYear = 2028,
            Currency = "GBP",
            Amount = 2500,
            Cvv = "012"
        };
    }

    [Fact]
    public async Task ProcessPaymentAsync_InvalidRequest_ReturnsRejectedWithoutCallingBankOrStoring()
    {
        StubBankClient bankClient = new(_ => Task.FromResult(new BankPaymentResponse { Authorized = true }));
        SpyPaymentsRepository repository = new();
        PaymentService service = new(
            new PaymentValidator(new FakeTimeProvider(FixedUtcNow)),
            bankClient,
            repository,
            NullLogger<PaymentService>.Instance);

        PostPaymentRequest invalidRequest = CreateValidRequest();
        invalidRequest.CardNumber = "123";

        ProcessPaymentResult result = await service.ProcessPaymentAsync(invalidRequest);

        Assert.Equal(ProcessPaymentOutcome.Rejected, result.Outcome);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, bankClient.CallCount);
        Assert.Equal(0, repository.AddCount);
    }

    [Fact]
    public async Task ProcessPaymentAsync_Authorized_StoresLastFourDigitsAndFormatsExpiryDate()
    {
        StubBankClient bankClient = new(_ => Task.FromResult(new BankPaymentResponse
        {
            Authorized = true,
            AuthorizationCode = "auth-123"
        }));
        PaymentsRepository repository = new();
        PaymentService service = new(
            new PaymentValidator(new FakeTimeProvider(FixedUtcNow)),
            bankClient,
            repository,
            NullLogger<PaymentService>.Instance);

        ProcessPaymentResult result = await service.ProcessPaymentAsync(CreateValidRequest("2222405343240015", expiryMonth: 4));

        Assert.Equal(ProcessPaymentOutcome.Processed, result.Outcome);
        Assert.NotNull(result.Payment);
        Assert.Equal(PaymentStatus.Authorized, result.Payment!.Status);
        Assert.Equal("0015", result.Payment.CardNumberLastFour);
        Assert.Equal("04/2028", bankClient.LastRequest!.ExpiryDate);

        GetPaymentResponse? stored = await service.GetPaymentAsync(result.Payment.Id);
        Assert.NotNull(stored);
        Assert.Equal("0015", stored!.CardNumberLastFour);
        Assert.Equal(PaymentStatus.Authorized, stored.Status);
    }

    [Fact]
    public async Task ProcessPaymentAsync_Declined_StoresDeclinedPayment()
    {
        StubBankClient bankClient = new(_ => Task.FromResult(new BankPaymentResponse
        {
            Authorized = false,
            AuthorizationCode = string.Empty
        }));
        PaymentsRepository repository = new();
        PaymentService service = new(
            new PaymentValidator(new FakeTimeProvider(FixedUtcNow)),
            bankClient,
            repository,
            NullLogger<PaymentService>.Instance);

        ProcessPaymentResult result = await service.ProcessPaymentAsync(CreateValidRequest("2222405343248872"));

        Assert.Equal(ProcessPaymentOutcome.Processed, result.Outcome);
        Assert.NotNull(result.Payment);
        Assert.Equal(PaymentStatus.Declined, result.Payment!.Status);

        GetPaymentResponse? stored = await service.GetPaymentAsync(result.Payment.Id);
        Assert.NotNull(stored);
        Assert.Equal(PaymentStatus.Declined, stored!.Status);
    }

    [Fact]
    public async Task ProcessPaymentAsync_BankThrowsException_ReturnsBankUnavailable()
    {
        StubBankClient bankClient = new(_ =>
            throw new BankClientException("Unavailable", HttpStatusCode.ServiceUnavailable));
        SpyPaymentsRepository repository = new();
        PaymentService service = new(
            new PaymentValidator(new FakeTimeProvider(FixedUtcNow)),
            bankClient,
            repository,
            NullLogger<PaymentService>.Instance);

        ProcessPaymentResult result = await service.ProcessPaymentAsync(CreateValidRequest("2222405343248870"));

        Assert.Equal(ProcessPaymentOutcome.BankUnavailable, result.Outcome);
        Assert.Null(result.Payment);
        Assert.Equal(0, repository.AddCount);
    }
}