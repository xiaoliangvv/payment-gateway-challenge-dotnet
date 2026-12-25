using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Validation;

public interface IPaymentValidator
{
    IReadOnlyList<ValidationError> Validate(PostPaymentRequest request);
}