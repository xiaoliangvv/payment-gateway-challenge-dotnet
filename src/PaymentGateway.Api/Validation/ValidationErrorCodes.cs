namespace PaymentGateway.Api.Validation;

public static class ValidationErrorCodes
{
    public const string RequestRequired = "REQUEST_REQUIRED";
    public const string InvalidPayload = "INVALID_PAYLOAD";
    public const string InvalidFieldFormat = "INVALID_FIELD_FORMAT";

    public const string CardNumberRequired = "CARD_NUMBER_REQUIRED";
    public const string CardNumberInvalidLength = "CARD_NUMBER_INVALID_LENGTH";
    public const string CardNumberNotNumeric = "CARD_NUMBER_NOT_NUMERIC";

    public const string ExpiryMonthRequired = "EXPIRY_MONTH_REQUIRED";
    public const string ExpiryMonthOutOfRange = "EXPIRY_MONTH_OUT_OF_RANGE";
    public const string ExpiryYearRequired = "EXPIRY_YEAR_REQUIRED";
    public const string ExpiryYearInvalidFormat = "EXPIRY_YEAR_INVALID_FORMAT";
    public const string CardExpired = "CARD_EXPIRED";

    public const string CurrencyRequired = "CURRENCY_REQUIRED";
    public const string CurrencyInvalidLength = "CURRENCY_INVALID_LENGTH";
    public const string CurrencyUnsupported = "CURRENCY_UNSUPPORTED";

    public const string AmountRequired = "AMOUNT_REQUIRED";
    public const string AmountMustBePositive = "AMOUNT_MUST_BE_POSITIVE";

    public const string CvvRequired = "CVV_REQUIRED";
    public const string CvvInvalidLength = "CVV_INVALID_LENGTH";
    public const string CvvNotNumeric = "CVV_NOT_NUMERIC";
}
