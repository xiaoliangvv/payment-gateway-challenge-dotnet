namespace PaymentGateway.Api.Validation;

public sealed record ValidatedPaymentRequest(
    string CardNumber,
    int ExpiryMonth,
    int ExpiryYear,
    string Currency,
    int Amount,
    string Cvv);
