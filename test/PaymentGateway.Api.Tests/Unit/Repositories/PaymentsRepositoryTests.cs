using PaymentGateway.Api.Models;
using PaymentGateway.Api.Repositories;

namespace PaymentGateway.Api.Tests.Unit.Repositories;

[Trait("Category", "Unit")]
public class PaymentsRepositoryTests
{
    [Fact]
    public async Task GetAsync_UnknownId_ReturnsNull()
    {
        PaymentsRepository repository = new();

        Payment? result = await repository.GetAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task AddAsync_DuplicateId_ThrowsInvalidOperationExceptionAndPreservesOriginal()
    {
        PaymentsRepository repository = new();
        Guid id = Guid.NewGuid();
        Payment original = new(
            Id: id,
            Status: PaymentStatus.Authorized,
            CardNumberLastFour: "0015",
            ExpiryMonth: 12,
            ExpiryYear: 2028,
            Currency: "GBP",
            Amount: 1000);
        Payment duplicate = original with { Amount = 9999 };

        await repository.AddAsync(original);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.AddAsync(duplicate));
        Assert.Equal(original, await repository.GetAsync(id));
    }

    [Fact]
    public async Task AddAndGetAsync_ConcurrentOperations_AreThreadSafe()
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

        await Task.WhenAll(payments.Select(p => Task.Run(() => repository.AddAsync(p))));

        Payment?[] retrieved = await Task.WhenAll(payments.Select(p => Task.Run(() => repository.GetAsync(p.Id))));

        Assert.All(retrieved, Assert.NotNull);
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(payments[i], retrieved[i]);
        }
    }
}
