using System.Collections.Concurrent;

using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Repositories;

public class PaymentsRepository : IPaymentsRepository
{
    private readonly ConcurrentDictionary<Guid, Payment> _payments = new();

    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        cancellationToken.ThrowIfCancellationRequested();

        if (!_payments.TryAdd(payment.Id, payment))
        {
            throw new InvalidOperationException($"Payment with ID '{payment.Id}' already exists.");
        }

        return Task.CompletedTask;
    }

    public Task<Payment?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Payment? payment = _payments.TryGetValue(id, out Payment? found) ? found : null;
        return Task.FromResult(payment);
    }
}