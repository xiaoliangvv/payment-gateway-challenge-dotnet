using PaymentGateway.Api.Models.Requests;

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

    public IReadOnlyList<string> Validate(PostPaymentRequest request)
    {
        List<string> errors = [];

        if (request is null)
        {
            errors.Add("Payment request is required.");
            return errors;
        }

        ValidateCardNumber(request.CardNumber, errors);
        ValidateExpiryDate(request.ExpiryMonth, request.ExpiryYear, errors);
        ValidateCurrency(request.Currency, errors);
        ValidateAmount(request.Amount, errors);
        ValidateCvv(request.Cvv, errors);

        return errors;
    }

    private static void ValidateCardNumber(string? cardNumber, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(cardNumber))
        {
            errors.Add("Card number is required.");
            return;
        }

        if (cardNumber.Length < 14 || cardNumber.Length > 19)
        {
            errors.Add("Card number must be between 14 and 19 characters long.");
        }

        if (!cardNumber.All(char.IsAsciiDigit))
        {
            errors.Add("Card number must only contain numeric characters.");
        }
    }

    private void ValidateExpiryDate(int? expiryMonth, int? expiryYear, List<string> errors)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (expiryMonth is null)
        {
            errors.Add("Expiry month is required.");
        }
        else if (expiryMonth.Value < 1 || expiryMonth.Value > 12)
        {
            errors.Add("Expiry month must be between 1 and 12.");
        }

        if (expiryYear is null)
        {
            errors.Add("Expiry year is required.");
        }
        else if (expiryYear.Value > 9999)
        {
            errors.Add("Expiry year must be a 4-digit year.");
        }
        else if (expiryMonth is >= 1 and <= 12)
        {
            bool isInFuture = expiryYear.Value > now.Year
                || (expiryYear.Value == now.Year && expiryMonth.Value >= now.Month);

            if (!isInFuture)
            {
                errors.Add("Expiry date must be in the future.");
            }
        }
        else if (expiryYear.Value < now.Year)
        {
            errors.Add("Expiry year must be in the future.");
        }
    }

    private static void ValidateCurrency(string? currency, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            errors.Add("Currency is required.");
            return;
        }

        if (currency.Length != 3)
        {
            errors.Add("Currency must be 3 characters long.");
            return;
        }

        if (!SupportedCurrencies.Contains(currency))
        {
            errors.Add($"Currency '{currency}' is not supported. Supported currencies: {string.Join(", ", SupportedCurrencies)}.");
        }
    }

    private static void ValidateAmount(int? amount, List<string> errors)
    {
        if (amount is null)
        {
            errors.Add("Amount is required.");
            return;
        }

        if (amount.Value <= 0)
        {
            errors.Add("Amount must be greater than zero.");
        }
    }

    private static void ValidateCvv(string? cvv, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(cvv))
        {
            errors.Add("CVV is required.");
            return;
        }

        if (cvv.Length < 3 || cvv.Length > 4)
        {
            errors.Add("CVV must be 3 or 4 characters long.");
        }

        if (!cvv.All(char.IsAsciiDigit))
        {
            errors.Add("CVV must only contain numeric characters.");
        }
    }
}