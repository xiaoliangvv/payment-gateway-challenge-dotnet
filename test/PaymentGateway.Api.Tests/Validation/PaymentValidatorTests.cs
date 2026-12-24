using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Tests.Validation;

public class PaymentValidatorTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return _utcNow;
        }
    }

    private readonly PaymentValidator _validator = new(new FakeTimeProvider(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero)));

    private static PostPaymentRequest CreateValidRequest()
    {
        return new PostPaymentRequest
        {
            CardNumber = "2222405343248877",
            ExpiryMonth = 12,
            ExpiryYear = 2027,
            Currency = "GBP",
            Amount = 1050,
            Cvv = "123"
        };
    }

    [Theory]
    [InlineData("12345678901234", "GBP", "123")]
    [InlineData("1234567890123456789", "USD", "0123")]
    [InlineData("0000111122220015", "EUR", "012")]
    public void Validate_ValidRequests_ReturnsNoErrors(string cardNumber, string currency, string cvv)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.CardNumber = cardNumber;
        request.Currency = currency;
        request.Cvv = cvv;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_CurrentMonthAndYear_IsValid()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = 6;
        request.ExpiryYear = 2026;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234567890123")]
    [InlineData("12345678901234567890")]
    [InlineData("1234567890123a")]
    [InlineData("1234 5678 9012 3456")]
    public void Validate_InvalidCardNumber_ReturnsError(string? cardNumber)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.CardNumber = cardNumber;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void Validate_InvalidExpiryMonth_ReturnsError(int? expiryMonth)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }

    [Theory]
    [InlineData(5, 2026)]
    [InlineData(12, 2025)]
    [InlineData(1, 2020)]
    public void Validate_PastExpiryDate_ReturnsError(int expiryMonth, int expiryYear)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;
        request.ExpiryYear = expiryYear;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Contains("Expiry date must be in the future", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_MissingExpiryYear_ReturnsError()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = null;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_ExpiryYearExceedsFourDigits_ReturnsError()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = 10000;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Contains("4-digit year", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("GB")]
    [InlineData("GBPP")]
    [InlineData("JPY")]
    [InlineData("gbp")]
    public void Validate_InvalidCurrency_ReturnsError(string? currency)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Currency = currency;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-100)]
    public void Validate_InvalidAmount_ReturnsError(int? amount)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Amount = amount;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("12a")]
    public void Validate_InvalidCvv_ReturnsError(string? cvv)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Cvv = cvv;

        IReadOnlyList<string> errors = _validator.Validate(request);

        Assert.NotEmpty(errors);
    }
}