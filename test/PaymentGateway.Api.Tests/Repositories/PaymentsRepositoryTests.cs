using PaymentGateway.Api.Models;
using PaymentGateway.Api.Repositories;

namespace PaymentGateway.Api.Tests.Repositories;

public class PaymentsRepositoryTests
{
    [Fact]
    public void Get_UnknownId_ReturnsNull()
    {
        PaymentsRepository repository = new();

        Payment? result = repository.Get(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task AddAndGet_ConcurrentOperations_AreThreadSafe()
    {
        PaymentsRepository repository = new();
        const int count = 100;

        Payment[] payments = Enumerable.Range(0, count)
            .Select(i => new Payment(
                Id: Guid.NewGuid(),
                Status: PaymentStatus.Authorized,
                CardNumberLastFour: (1000 + i).ToString(),
                ExpiryMonth: 12,
                ExpiryYear: 2028,
                Currency: "GBP",
                Amount: 100 + i))
            .ToArray();

        await Task.WhenAll(payments.Select(p => Task.Run(() => repository.Add(p))));

        Payment?[] retrieved = await Task.WhenAll(payments.Select(p => Task.Run(() => repository.Get(p.Id))));

        Assert.All(retrieved, Assert.NotNull);
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(payments[i], retrieved[i]);
        }
    }
}
