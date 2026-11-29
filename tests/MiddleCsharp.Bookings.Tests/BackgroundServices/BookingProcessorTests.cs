using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Domain.Enums;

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
    public async Task ProcessAsync_PendingBooking_ConfirmsAndPublishes()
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

        var published = Assert.Single(_app.Publisher.Confirmed);
        Assert.Equal(booking.Id, published.BookingId);
        Assert.Equal(eventId, published.EventId);
        Assert.Equal(_userId, published.UserId);
        Assert.Equal(1, published.Seats);
        Assert.Equal(Now.UtcDateTime, published.ConfirmedAt);
    }

    [Fact]
    public async Task ProcessAsync_UnknownBooking_ReturnsFalse()
    {
        var processed = await Processor.ProcessAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.False(processed);
        Assert.Empty(_app.Publisher.Confirmed);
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
        Assert.Empty(_app.Publisher.Confirmed);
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
        Assert.Empty(_app.Publisher.Confirmed);
    }

    [Fact]
    public async Task ProcessAsync_PublishesConfirmationWhileHoldingTheStateLock()
    {
        // Arrange
        var lockTracker = new TrackingBookingStateLock();
        using var app = new TestApplication(
            configureServices: services =>
                services.Replace(ServiceDescriptor.Singleton<IBookingStateLock>(lockTracker)));

        var booking = await app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        var lockWasHeld = false;

        app.Publisher.ConfirmedPublished = _ =>
        {
            lockWasHeld = lockTracker.IsHeld;
            return Task.CompletedTask;
        };

        // Act
        var processed = await app.Get<BookingProcessor>().ProcessAsync(
            booking.Id,
            CancellationToken.None);

        // Assert
        Assert.True(processed);
        Assert.True(lockWasHeld);
    }

    [Fact]
    public async Task ProcessAsync_PublishFailure_KeepsBookingConfirmed()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), _userId, CreatedAt);
        _app.Publisher.PublishException = new InvalidOperationException("kafka is down");

        // Act
        var processed = await Processor.ProcessAsync(booking.Id, CancellationToken.None);

        // Assert
        Assert.True(processed);
        Assert.Equal(BookingStatus.Confirmed, (await _app.GetBookingAsync(booking.Id)).Status);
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
    }
}
