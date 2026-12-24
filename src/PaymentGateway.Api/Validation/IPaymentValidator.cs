using PaymentGateway.Api.Models.Requests;

namespace PaymentGateway.Api.Validation;

public interface IPaymentValidator
{
    IReadOnlyList<string> Validate(PostPaymentRequest request);
}