using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Tests.BackgroundServices;

public class BookingProcessorTests : IDisposable
{
    private static readonly DateTime CreatedAt = new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 5, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly TestApplication _app = new(new FixedTimeProvider(Now));

    private BookingProcessor Processor => _app.Get<BookingProcessor>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task ProcessAsync_PendingBooking_ConfirmsAndQueuesConfirmation()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var booking = await _app.CreatePendingBookingAsync(eventId, _userId, CreatedAt);

        // Act
        var processed = await Processor.ProcessAsync(booking.Id, CancellationToken.None);

        // Assert
        Assert.True(processed);

        var stored = await _app.GetBookingAsync(booking.Id);
        Assert.Equal(BookingStatus.Confirmed, stored.Status);
        Assert.Equal(Now.UtcDateTime, stored.ProcessedAt);

        var queued = Assert.Single(await _app.GetPendingOutboxAsync());
        Assert.Equal(KafkaTopics.BookingConfirmed, queued.Topic);
        Assert.Equal(eventId.ToString(), queued.Key);
        Assert.Equal(Now.UtcDateTime, queued.CreatedAt);
        Assert.Null(queued.PublishedAt);

        var message = JsonSerializer.Deserialize<BookingConfirmed>(queued.Payload, KafkaJson.Options);
        Assert.NotNull(message);
        Assert.Equal(booking.Id, message.BookingId);
        Assert.Equal(eventId, message.EventId);
        Assert.Equal(_userId, message.UserId);
        Assert.Equal(1, message.Seats);
        Assert.Equal(Now.UtcDateTime, message.ConfirmedAt);

        Assert.Empty(_app.Publisher.Published);
    }

    [Fact]
    public async Task ProcessAsync_UnknownBooking_ReturnsFalse()
    {
        var processed = await Processor.ProcessAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.False(processed);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task ProcessAsync_AlreadyRejectedBooking_IsSkipped()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        await _app.RejectDirectlyAsync(booking.Id, CreatedAt.AddSeconds(1));

        // Act
        var processed = await Processor.ProcessAsync(booking.Id, CancellationToken.None);

        // Assert
        Assert.False(processed);
        Assert.Equal(BookingStatus.Rejected, (await _app.GetBookingAsync(booking.Id)).Status);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task ProcessAsync_CancelledBooking_IsSkipped()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        using (var scope = _app.CreateScope())
        {
            var context = scope.ServiceProvider
                .GetRequiredService<MiddleCsharp.Bookings.Infrastructure.Persistence.BookingsDbContext>();
            var stored = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .SingleAsync(context.Bookings, item => item.Id == booking.Id);
            stored.Cancel(CreatedAt.AddSeconds(1));
            await context.SaveChangesAsync();
        }

        // Act
        var processed = await Processor.ProcessAsync(booking.Id, CancellationToken.None);

        // Assert
        Assert.False(processed);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task ProcessAsync_DoesNotPublishSynchronously()
    {
        // Arrange: publication is delegated to the outbox worker, so an unavailable
        // broker must not affect the confirmation transaction.
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        _app.Publisher.PublishException = new InvalidOperationException("kafka is down");

        // Act
        var processed = await Processor.ProcessAsync(booking.Id, CancellationToken.None);

        // Assert
        Assert.True(processed);
        Assert.Equal(BookingStatus.Confirmed, (await _app.GetBookingAsync(booking.Id)).Status);
        Assert.Single(await _app.GetPendingOutboxAsync());
        Assert.Empty(_app.Publisher.Published);
    }

    [Fact]
    public async Task ProcessAsync_Cancellation_ThrowsAndLeavesBookingPending()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        using var cancellationTokenSource = new CancellationTokenSource();
        cancellationTokenSource.Cancel();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Processor.ProcessAsync(booking.Id, cancellationTokenSource.Token));

        Assert.Equal(BookingStatus.Pending, (await _app.GetBookingAsync(booking.Id)).Status);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }
}
