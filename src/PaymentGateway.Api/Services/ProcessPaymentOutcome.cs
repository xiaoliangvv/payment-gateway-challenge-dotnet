namespace PaymentGateway.Api.Services;

public enum ProcessPaymentOutcome
{
    Processed,
    Rejected,
    BankUnavailable
}