using System.Diagnostics.CodeAnalysis;

using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Validation;

public class PaymentValidator : IPaymentValidator
{
    private static readonly HashSet<string> SupportedCurrencies = new(StringComparer.Ordinal)
    {
        "GBP",
        "USD",
        "EUR"
    };

    private readonly TimeProvider _timeProvider;

    public PaymentValidator(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public bool TryValidate(
        PostPaymentRequest? request,
        [NotNullWhen(true)] out ValidatedPaymentRequest? validatedRequest,
        out IReadOnlyList<ValidationError> errors)
    {
        List<ValidationError> errorList = [];

        if (request is null)
        {
            errorList.Add(new ValidationError("request", ValidationErrorCodes.RequestRequired, "Payment request is required."));
            validatedRequest = null;
            errors = errorList;
            return false;
        }

        ValidateCardNumber(request.CardNumber, errorList);
        ValidateExpiryDate(request.ExpiryMonth, request.ExpiryYear, errorList);
        ValidateCurrency(request.Currency, errorList);
        ValidateAmount(request.Amount, errorList);
        ValidateCvv(request.Cvv, errorList);

        if (errorList.Count > 0)
        {
            validatedRequest = null;
            errors = errorList;
            return false;
        }

        validatedRequest = new ValidatedPaymentRequest(
            CardNumber: request.CardNumber!,
            ExpiryMonth: request.ExpiryMonth!.Value,
            ExpiryYear: request.ExpiryYear!.Value,
            Currency: request.Currency!,
            Amount: request.Amount!.Value,
            Cvv: request.Cvv!);
        errors = [];
        return true;
    }

    private static void ValidateCardNumber(string? cardNumber, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(cardNumber))
        {
            errors.Add(new ValidationError("cardNumber", ValidationErrorCodes.CardNumberRequired, "Card number is required."));
            return;
        }

        if (cardNumber.Length < 14 || cardNumber.Length > 19)
        {
            errors.Add(new ValidationError("cardNumber", ValidationErrorCodes.CardNumberInvalidLength, "Card number must be between 14 and 19 characters long."));
        }

        if (!cardNumber.All(char.IsAsciiDigit))
        {
            errors.Add(new ValidationError("cardNumber", ValidationErrorCodes.CardNumberNotNumeric, "Card number must only contain numeric characters."));
        }
    }

    private void ValidateExpiryDate(int? expiryMonth, int? expiryYear, List<ValidationError> errors)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (expiryMonth is null)
        {
            errors.Add(new ValidationError("expiryMonth", ValidationErrorCodes.ExpiryMonthRequired, "Expiry month is required."));
        }
        else if (expiryMonth.Value < 1 || expiryMonth.Value > 12)
        {
            errors.Add(new ValidationError("expiryMonth", ValidationErrorCodes.ExpiryMonthOutOfRange, "Expiry month must be between 1 and 12."));
        }

        if (expiryYear is null)
        {
            errors.Add(new ValidationError("expiryYear", ValidationErrorCodes.ExpiryYearRequired, "Expiry year is required."));
        }
        else if (expiryYear.Value > 9999)
        {
            errors.Add(new ValidationError("expiryYear", ValidationErrorCodes.ExpiryYearInvalidFormat, "Expiry year must be a 4-digit year."));
        }
        else if (expiryMonth is >= 1 and <= 12)
        {
            bool isInFuture = expiryYear.Value > now.Year
                || (expiryYear.Value == now.Year && expiryMonth.Value >= now.Month);

            if (!isInFuture)
            {
                errors.Add(new ValidationError("expiryDate", ValidationErrorCodes.CardExpired, "Expiry date must be in the future."));
            }
        }
        else if (expiryYear.Value < now.Year)
        {
            errors.Add(new ValidationError("expiryYear", ValidationErrorCodes.CardExpired, "Expiry year must be in the future."));
        }
    }

    private static void ValidateCurrency(string? currency, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            errors.Add(new ValidationError("currency", ValidationErrorCodes.CurrencyRequired, "Currency is required."));
            return;
        }

        if (currency.Length != 3)
        {
            errors.Add(new ValidationError("currency", ValidationErrorCodes.CurrencyInvalidLength, "Currency must be 3 characters long."));
            return;
        }

        if (!SupportedCurrencies.Contains(currency))
        {
            errors.Add(new ValidationError(
                "currency",
                ValidationErrorCodes.CurrencyUnsupported,
                $"Currency '{currency}' is not supported. Supported currencies: {string.Join(", ", SupportedCurrencies)}."));
        }
    }

    private static void ValidateAmount(int? amount, List<ValidationError> errors)
    {
        if (amount is null)
        {
            errors.Add(new ValidationError("amount", ValidationErrorCodes.AmountRequired, "Amount is required."));
            return;
        }

        if (amount.Value <= 0)
        {
            errors.Add(new ValidationError("amount", ValidationErrorCodes.AmountMustBePositive, "Amount must be greater than zero."));
        }
    }

    private static void ValidateCvv(string? cvv, List<ValidationError> errors)
    {
        if (string.IsNullOrWhiteSpace(cvv))
        {
            errors.Add(new ValidationError("cvv", ValidationErrorCodes.CvvRequired, "CVV is required."));
            return;
        }

        if (cvv.Length < 3 || cvv.Length > 4)
        {
            errors.Add(new ValidationError("cvv", ValidationErrorCodes.CvvInvalidLength, "CVV must be 3 or 4 characters long."));
        }

        if (!cvv.All(char.IsAsciiDigit))
        {
            errors.Add(new ValidationError("cvv", ValidationErrorCodes.CvvNotNumeric, "CVV must only contain numeric characters."));
        }
    }
}