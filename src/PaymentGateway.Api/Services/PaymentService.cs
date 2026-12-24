using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Repositories;
using PaymentGateway.Api.Validation;

namespace PaymentGateway.Api.Services;

public class PaymentService : IPaymentService
{
    private readonly IPaymentValidator _validator;
    private readonly IBankClient _bankClient;
    private readonly IPaymentsRepository _paymentsRepository;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        IPaymentValidator validator,
        IBankClient bankClient,
        IPaymentsRepository paymentsRepository,
        ILogger<PaymentService> logger)
    {
        _validator = validator;
        _bankClient = bankClient;
        _paymentsRepository = paymentsRepository;
        _logger = logger;
    }

    public async Task<ProcessPaymentResult> ProcessPaymentAsync(PostPaymentRequest request, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> errors = _validator.Validate(request);
        if (errors.Count > 0)
        {
            return ProcessPaymentResult.Rejected(errors);
        }

        string cardNumber = request.CardNumber!;
        int expiryMonth = request.ExpiryMonth!.Value;
        int expiryYear = request.ExpiryYear!.Value;
        string currency = request.Currency!;
        int amount = request.Amount!.Value;
        string cvv = request.Cvv!;

        BankPaymentRequest bankRequest = new()
        {
            CardNumber = cardNumber,
            ExpiryDate = $"{expiryMonth:D2}/{expiryYear}",
            Currency = currency,
            Amount = amount,
            Cvv = cvv
        };

        BankPaymentResponse bankResponse;
        try
        {
            bankResponse = await _bankClient.ProcessPaymentAsync(bankRequest, cancellationToken);
        }
        catch (BankClientException)
        {
            return ProcessPaymentResult.BankUnavailable();
        }

        Payment payment = new(
            Id: Guid.NewGuid(),
            Status: bankResponse.Authorized ? PaymentStatus.Authorized : PaymentStatus.Declined,
            CardNumberLastFour: cardNumber[^4..],
            ExpiryMonth: expiryMonth,
            ExpiryYear: expiryYear,
            Currency: currency,
            Amount: amount);

        _paymentsRepository.Add(payment);

        _logger.LogInformation(
            "Processed payment {PaymentId} with status {Status} for {Amount} {Currency}.",
            payment.Id,
            payment.Status,
            payment.Amount,
            payment.Currency);

        PostPaymentResponse response = new()
        {
            Id = payment.Id,
            Status = payment.Status,
            CardNumberLastFour = payment.CardNumberLastFour,
            ExpiryMonth = payment.ExpiryMonth,
            ExpiryYear = payment.ExpiryYear,
            Currency = payment.Currency,
            Amount = payment.Amount
        };

        return ProcessPaymentResult.Processed(response);
    }

    public GetPaymentResponse? GetPayment(Guid id)
    {
        Payment? payment = _paymentsRepository.Get(id);
        if (payment is null)
        {
            return null;
        }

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