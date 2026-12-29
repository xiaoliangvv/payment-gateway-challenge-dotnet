using System.Diagnostics.CodeAnalysis;

using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Validation;

public interface IPaymentValidator
{
    bool TryValidate(
        PostPaymentRequest? request,
        [NotNullWhen(true)] out ValidatedPaymentRequest? validatedRequest,
        out IReadOnlyList<ValidationError> errors);
}