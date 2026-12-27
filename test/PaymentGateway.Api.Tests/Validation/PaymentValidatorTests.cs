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
    public void TryValidate_ValidRequests_ReturnsTrueAndValidatedRequest(string cardNumber, string currency, string cvv)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.CardNumber = cardNumber;
        request.Currency = currency;
        request.Cvv = cvv;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.True(isValid);
        Assert.Empty(errors);
        Assert.NotNull(validated);
        Assert.Equal(cardNumber, validated!.CardNumber);
        Assert.Equal(12, validated.ExpiryMonth);
        Assert.Equal(2027, validated.ExpiryYear);
        Assert.Equal(currency, validated.Currency);
        Assert.Equal(1050, validated.Amount);
        Assert.Equal(cvv, validated.Cvv);
    }

    [Fact]
    public void TryValidate_CurrentMonthAndYear_IsValid()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = 6;
        request.ExpiryYear = 2026;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.True(isValid);
        Assert.Empty(errors);
        Assert.NotNull(validated);
    }

    [Fact]
    public void TryValidate_NullRequest_ReturnsRequestRequiredErrorCode()
    {
        bool isValid = _validator.TryValidate(null, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "request" && e.Code == ValidationErrorCodes.RequestRequired);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CardNumberRequired)]
    [InlineData("", ValidationErrorCodes.CardNumberRequired)]
    [InlineData("1234567890123", ValidationErrorCodes.CardNumberInvalidLength)]
    [InlineData("12345678901234567890", ValidationErrorCodes.CardNumberInvalidLength)]
    [InlineData("1234567890123a", ValidationErrorCodes.CardNumberNotNumeric)]
    [InlineData("1234 5678 9012 3456", ValidationErrorCodes.CardNumberNotNumeric)]
    public void TryValidate_InvalidCardNumber_ReturnsExpectedErrorCode(string? cardNumber, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.CardNumber = cardNumber;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "cardNumber" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.ExpiryMonthRequired)]
    [InlineData(0, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    [InlineData(13, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    [InlineData(-1, ValidationErrorCodes.ExpiryMonthOutOfRange)]
    public void TryValidate_InvalidExpiryMonth_ReturnsExpectedErrorCode(int? expiryMonth, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "expiryMonth" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(5, 2026)]
    [InlineData(12, 2025)]
    [InlineData(1, 2020)]
    public void TryValidate_PastExpiryDate_ReturnsCardExpiredErrorCode(int expiryMonth, int expiryYear)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryMonth = expiryMonth;
        request.ExpiryYear = expiryYear;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "expiryDate" && e.Code == ValidationErrorCodes.CardExpired);
    }

    [Fact]
    public void TryValidate_MissingExpiryYear_ReturnsRequiredErrorCode()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = null;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "expiryYear" && e.Code == ValidationErrorCodes.ExpiryYearRequired);
    }

    [Fact]
    public void TryValidate_ExpiryYearExceedsFourDigits_ReturnsInvalidFormatErrorCode()
    {
        PostPaymentRequest request = CreateValidRequest();
        request.ExpiryYear = 10000;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "expiryYear" && e.Code == ValidationErrorCodes.ExpiryYearInvalidFormat);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CurrencyRequired)]
    [InlineData("", ValidationErrorCodes.CurrencyRequired)]
    [InlineData("GB", ValidationErrorCodes.CurrencyInvalidLength)]
    [InlineData("GBPP", ValidationErrorCodes.CurrencyInvalidLength)]
    [InlineData("JPY", ValidationErrorCodes.CurrencyUnsupported)]
    [InlineData("gbp", ValidationErrorCodes.CurrencyUnsupported)]
    public void TryValidate_InvalidCurrency_ReturnsExpectedErrorCode(string? currency, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Currency = currency;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "currency" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.AmountRequired)]
    [InlineData(0, ValidationErrorCodes.AmountMustBePositive)]
    [InlineData(-100, ValidationErrorCodes.AmountMustBePositive)]
    public void TryValidate_InvalidAmount_ReturnsExpectedErrorCode(int? amount, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Amount = amount;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "amount" && e.Code == expectedCode);
    }

    [Theory]
    [InlineData(null, ValidationErrorCodes.CvvRequired)]
    [InlineData("", ValidationErrorCodes.CvvRequired)]
    [InlineData("12", ValidationErrorCodes.CvvInvalidLength)]
    [InlineData("12345", ValidationErrorCodes.CvvInvalidLength)]
    [InlineData("12a", ValidationErrorCodes.CvvNotNumeric)]
    public void TryValidate_InvalidCvv_ReturnsExpectedErrorCode(string? cvv, string expectedCode)
    {
        PostPaymentRequest request = CreateValidRequest();
        request.Cvv = cvv;

        bool isValid = _validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors);

        Assert.False(isValid);
        Assert.Null(validated);
        Assert.Contains(errors, e => e.Field == "cvv" && e.Code == expectedCode);
    }
}