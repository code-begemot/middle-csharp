using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Application.Services;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Tests.BackgroundServices;

public class OutboxPublishServiceTests : IDisposable
{
    private static readonly DateTime CreatedAt = new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 5, TimeSpan.Zero);

    private readonly TestApplication _app = new(new FixedTimeProvider(Now));

    private OutboxPublishService Publisher => _app.Get<OutboxPublishService>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task PublishPendingAsync_NoMessages_ReturnsZero()
    {
        var published = await Publisher.PublishPendingAsync(CancellationToken.None);

        Assert.Equal(0, published);
        Assert.Empty(_app.Publisher.Published);
    }

    [Fact]
    public async Task PublishPendingAsync_QueuedMessage_PublishesAndMarksIt()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var booking = await _app.CreatePendingBookingAsync(eventId, Guid.NewGuid(), CreatedAt);
        await _app.Get<BookingProcessor>().ProcessAsync(booking.Id, CancellationToken.None);

        // Act
        var published = await Publisher.PublishPendingAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, published);

        var message = Assert.Single(_app.Publisher.Published);
        Assert.Equal(KafkaTopics.BookingConfirmed, message.Topic);
        Assert.Equal(eventId.ToString(), message.Key);

        var stored = Assert.Single(await _app.GetAllOutboxAsync());
        Assert.Equal(Now.UtcDateTime, stored.PublishedAt);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task PublishPendingAsync_PublishFailure_LeavesMessagePending()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid(), CreatedAt);
        await _app.Get<BookingProcessor>().ProcessAsync(booking.Id, CancellationToken.None);
        _app.Publisher.PublishException = new InvalidOperationException("kafka is down");

        // Act & Assert: the row is not marked published, so the next poll retries it.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Publisher.PublishPendingAsync(CancellationToken.None));

        Assert.Empty(_app.Publisher.Published);
        Assert.Single(await _app.GetPendingOutboxAsync());

        // Act: the broker recovered.
        _app.Publisher.PublishException = null;
        var published = await Publisher.PublishPendingAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, published);
        Assert.Single(_app.Publisher.Published);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task PublishPendingAsync_MultipleMessages_PreserveInsertionOrder()
    {
        // Arrange: confirmation first, then the cancellation of the same booking.
        var userId = Guid.NewGuid();
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), userId, CreatedAt);
        await _app.Get<BookingProcessor>().ProcessAsync(booking.Id, CancellationToken.None);
        await _app.Get<IBookingService>().CancelBookingAsync(booking.Id, userId, isAdmin: false);

        // Act
        var published = await Publisher.PublishPendingAsync(CancellationToken.None);

        // Assert
        Assert.Equal(2, published);
        Assert.Equal(
            new[] { KafkaTopics.BookingConfirmed, KafkaTopics.BookingCancelled },
            _app.Publisher.Published.Select(message => message.Topic).ToArray());
    }
}
