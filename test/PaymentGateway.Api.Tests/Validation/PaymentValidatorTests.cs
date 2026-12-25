using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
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

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_CurrentMonthAndYear_IsValid()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = 6;
        request.ExpiryYear = 2026;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CardNumberRequired)]
    [InlineData("", ValidationErrorCodes.CardNumberRequired)]
    [InlineData("1234567890123", ValidationErrorCodes.CardNumberInvalidLength)]
    [InlineData("12345678901234567890", ValidationErrorCodes.CardNumberInvalidLength)]
    [InlineData("1234567890123a", ValidationErrorCodes.CardNumberNotNumeric)]
    [InlineData("1234 5678 9012 3456", ValidationErrorCodes.CardNumberNotNumeric)]
    public void Validate_InvalidCardNumber_ReturnsExpectedErrorCode(string? cardNumber, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.CardNumber = cardNumber;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "cardNumber" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.ExpiryMonthRequired)]
    [InlineData(0, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    [InlineData(13, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    [InlineData(-1, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    public void Validate_InvalidExpiryMonth_ReturnsExpectedErrorCode(int? expiryMonth, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "expiryMonth" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(5, 2026)]
    [InlineData(12, 2025)]
    [InlineData(1, 2020)]
    public void Validate_PastExpiryDate_ReturnsCardExpiredErrorCode(int expiryMonth, int expiryYear)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;
        request.ExpiryYear = expiryYear;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "expiryDate" && e.Code == ValidationErrorCodes.CardExpired);
    }

    [Fact]
    public void Validate_MissingExpiryYear_ReturnsRequiredErrorCode()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = null;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "expiryYear" && e.Code == ValidationErrorCodes.ExpiryYearRequired);
    }

    [Fact]
    public void Validate_ExpiryYearExceedsFourDigits_ReturnsInvalidFormatErrorCode()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = 10000;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "expiryYear" && e.Code == ValidationErrorCodes.ExpiryYearInvalidFormat);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CurrencyRequired)]
    [InlineData("", ValidationErrorCodes.CurrencyRequired)]
    [InlineData("GB", ValidationErrorCodes.CurrencyInvalidLength)]
    [InlineData("GBPP", ValidationErrorCodes.CurrencyInvalidLength)]
    [InlineData("JPY", ValidationErrorCodes.CurrencyUnsupported)]
    [InlineData("gbp", ValidationErrorCodes.CurrencyUnsupported)]
    public void Validate_InvalidCurrency_ReturnsExpectedErrorCode(string? currency, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Currency = currency;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "currency" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.AmountRequired)]
    [InlineData(0, ValidationErrorCodes.AmountMustBePositive)]
    [InlineData(-100, ValidationErrorCodes.AmountMustBePositive)]
    public void Validate_InvalidAmount_ReturnsExpectedErrorCode(int? amount, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Amount = amount;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "amount" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CvvRequired)]
    [InlineData("", ValidationErrorCodes.CvvRequired)]
    [InlineData("12", ValidationErrorCodes.CvvInvalidLength)]
    [InlineData("12345", ValidationErrorCodes.CvvInvalidLength)]
    [InlineData("12a", ValidationErrorCodes.CvvNotNumeric)]
    public void Validate_InvalidCvv_ReturnsExpectedErrorCode(string? cvv, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Cvv = cvv;

        IReadOnlyList<ValidationError> errors = _validator.Validate(request);

        Assert.Contains(errors, e => e.Field == "cvv" && e.Code == expectedCode);
    }
}