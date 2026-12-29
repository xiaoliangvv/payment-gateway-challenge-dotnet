using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public interface IPaymentService
{
    Task<ProcessPaymentResult> ProcessPaymentAsync(PostPaymentRequest request, CancellationToken cancellationToken = default);
    Task<GetPaymentResponse?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default);
}