using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Bookings.Domain.Entities;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class OutboxRepositoryTests : BookingsRepositoryTestBase
{
    private static readonly DateTime CreatedAt =
        new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);

    public OutboxRepositoryTests(PostgresFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task GetPendingAsync_ReturnsUnpublishedMessagesInInsertionOrder()
    {
        // Arrange
        var first = OutboxMessage.Create(
            "booking-confirmed",
            Guid.NewGuid().ToString(),
            """{"bookingId":"first"}""",
            CreatedAt);
        var second = OutboxMessage.Create(
            "booking-cancelled",
            Guid.NewGuid().ToString(),
            """{"bookingId":"second"}""",
            CreatedAt.AddSeconds(1));

        await Outbox.AddAsync(first);
        await Outbox.AddAsync(second);
        await UnitOfWork.SaveChangesAsync();

        // Act
        var pending = await Outbox.GetPendingAsync(batchSize: 10);

        // Assert
        Assert.Equal(new[] { first.Id, second.Id }, pending.Select(message => message.Id));
        Assert.All(pending, message => Assert.Null(message.PublishedAt));
    }

    [Fact]
    public async Task GetPendingAsync_RespectsBatchSize()
    {
        // Arrange
        for (var i = 0; i < 3; i++)
        {
            await Outbox.AddAsync(OutboxMessage.Create(
                "booking-confirmed",
                Guid.NewGuid().ToString(),
                $$"""{"index":{{i}}}""",
                CreatedAt.AddSeconds(i)));
        }

        await UnitOfWork.SaveChangesAsync();

        // Act
        var pending = await Outbox.GetPendingAsync(batchSize: 2);

        // Assert
        Assert.Equal(2, pending.Count);
    }

    [Fact]
    public async Task MarkPublished_RemovesMessageFromPending()
    {
        // Arrange
        var message = OutboxMessage.Create(
            "booking-confirmed",
            Guid.NewGuid().ToString(),
            """{"bookingId":"published"}""",
            CreatedAt);

        await Outbox.AddAsync(message);
        await UnitOfWork.SaveChangesAsync();

        var pending = Assert.Single(await Outbox.GetPendingAsync(batchSize: 10));

        // Act
        pending.MarkPublished(CreatedAt.AddMinutes(1));
        await UnitOfWork.SaveChangesAsync();

        // Assert
        Assert.Empty(await Outbox.GetPendingAsync(batchSize: 10));

        await using var verify = CreateContext();
        var stored = await verify.OutboxMessages
            .AsNoTracking()
            .SingleAsync(item => item.Id == message.Id);

        Assert.Equal(CreatedAt.AddMinutes(1), stored.PublishedAt);
    }
}
