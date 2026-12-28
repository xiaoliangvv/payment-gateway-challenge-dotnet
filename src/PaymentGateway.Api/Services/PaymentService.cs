using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Observability;
using PaymentGateway.Api.Repositories;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Services;

public class PaymentService : IPaymentService
{
    private readonly IPaymentValidator _validator;
    private readonly IBankClient _bankClient;
    private readonly IPaymentsRepository _paymentsRepository;
    private readonly ILogger<PaymentService> _logger;
    private readonly PaymentMetrics? _metrics;

    public PaymentService(
        IPaymentValidator validator,
        IBankClient bankClient,
        IPaymentsRepository paymentsRepository,
        ILogger<PaymentService> logger,
        PaymentMetrics? metrics = null)
    {
        _validator = validator;
        _bankClient = bankClient;
        _paymentsRepository = paymentsRepository;
        _logger = logger;
        _metrics = metrics;
    }

    public async Task<ProcessPaymentResult> ProcessPaymentAsync(PostPaymentRequest request, CancellationToken cancellationToken = default)
    {
        if (!_validator.TryValidate(request, out ValidatedPaymentRequest? validated, out IReadOnlyList<ValidationError> errors))
        {
            _metrics?.RecordPayment("rejected");
            _logger.LogWarning(
                "Payment request rejected with {ErrorCount} validation error(s).",
                errors.Count);
            return ProcessPaymentResult.Rejected(errors);
        }

        BankPaymentRequest bankRequest = new()
        {
            CardNumber = validated.CardNumber,
            ExpiryDate = $"{validated.ExpiryMonth:D2}/{validated.ExpiryYear}",
            Currency = validated.Currency,
            Amount = validated.Amount,
            Cvv = validated.Cvv
        };

        BankPaymentResponse bankResponse;
        try
        {
            bankResponse = await _bankClient.ProcessPaymentAsync(bankRequest, cancellationToken);
        }
        catch (BankClientException)
        {
            _metrics?.RecordPayment("bank_unavailable");
            return ProcessPaymentResult.BankUnavailable();
        }

        Payment payment = new(
            Id: Guid.NewGuid(),
            Status: bankResponse.Authorized ? PaymentStatus.Authorized : PaymentStatus.Declined,
            CardNumberLastFour: validated.CardNumber[^4..],
            ExpiryMonth: validated.ExpiryMonth,
            ExpiryYear: validated.ExpiryYear,
            Currency: validated.Currency,
            Amount: validated.Amount);

        await _paymentsRepository.AddAsync(payment, cancellationToken);
        _metrics?.RecordPayment(payment.Status == PaymentStatus.Authorized ? "authorized" : "declined");

        _logger.LogInformation(
            "Processed payment {PaymentId} with status {Status} for {Amount} {Currency}.",
            payment.Id,
            payment.Status,
            payment.Amount,
            payment.Currency);

        return ProcessPaymentResult.Processed(MapToPostResponse(payment));
    }

    public async Task<GetPaymentResponse?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Payment? payment = await _paymentsRepository.GetAsync(id, cancellationToken);
        if (payment is null)
        {
            _logger.LogWarning("Payment {PaymentId} was not found.", id);
            return null;
        }

        return MapToGetResponse(payment);
    }

    private static PostPaymentResponse MapToPostResponse(Payment payment)
    {
        return new PostPaymentResponse
        {
            Id = payment.Id,
            Status = payment.Status,
            CardNumberLastFour = payment.CardNumberLastFour,
            ExpiryMonth = payment.ExpiryMonth,
            ExpiryYear = payment.ExpiryYear,
            Currency = payment.Currency,
            Amount = payment.Amount
        };
    }

    private static GetPaymentResponse MapToGetResponse(Payment payment)
    {
        return new GetPaymentResponse
        {
            Id = payment.Id,
            Status = payment.Status,
            CardNumberLastFour = payment.CardNumberLastFour,
            ExpiryMonth = payment.ExpiryMonth,
            ExpiryYear = payment.ExpiryYear,
            Currency = payment.Currency,
            Amount = payment.Amount
        };
    }
}