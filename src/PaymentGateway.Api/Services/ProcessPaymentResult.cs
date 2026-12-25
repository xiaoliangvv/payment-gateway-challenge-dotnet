using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public class ProcessPaymentResult
{
    public ProcessPaymentOutcome Outcome { get; private init; }
    public PostPaymentResponse? Payment { get; private init; }
    public IReadOnlyList<ValidationError> Errors { get; private init; } = [];

    public static ProcessPaymentResult Processed(PostPaymentResponse payment)
    {
        return new ProcessPaymentResult
        {
            Outcome = ProcessPaymentOutcome.Processed,
            Payment = payment
        };
    }

    public static ProcessPaymentResult Rejected(IReadOnlyList<ValidationError> errors)
    {
        return new ProcessPaymentResult
        {
            Outcome = ProcessPaymentOutcome.Rejected,
            Errors = errors
        };
    }

    public static ProcessPaymentResult BankUnavailable()
    {
        return new ProcessPaymentResult
        {
            Outcome = ProcessPaymentOutcome.BankUnavailable
        };
    }
}