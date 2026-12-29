namespace PaymentGateway.Api.Models.Responses;

public class RejectedPaymentResponse
{
    public PaymentStatus Status { get; set; } = PaymentStatus.Rejected;
    public IReadOnlyList<ValidationError> Errors { get; set; } = [];
}