using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Tests.Services;

public class BookingRejectedHandlerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2025, 1, 10, 10, 0, 5, TimeSpan.Zero);
    private static readonly DateTime CreatedAt = new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);

    private readonly TestApplication _app = new(new FixedTimeProvider(Now));

    private IBookingRejectedHandler Handler => _app.Get<IBookingRejectedHandler>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task HandleRejected_ConfirmedBooking_RejectsIt()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid(), CreatedAt);
        await _app.ConfirmDirectlyAsync(booking.Id, CreatedAt.AddSeconds(1));

        // Act
        await Handler.HandleRejectedAsync(Message(booking.Id, booking.EventId));

        // Assert
        var stored = await _app.GetBookingAsync(booking.Id);
        Assert.Equal(BookingStatus.Rejected, stored.Status);
        Assert.Equal(Now.UtcDateTime, stored.ProcessedAt);
    }

    [Fact]
    public async Task HandleRejected_PendingBooking_RejectsIt()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid(), CreatedAt);

        // Act
        await Handler.HandleRejectedAsync(Message(booking.Id, booking.EventId));

        // Assert
        Assert.Equal(BookingStatus.Rejected, (await _app.GetBookingAsync(booking.Id)).Status);
    }

    [Fact]
    public async Task HandleRejected_RepeatedMessage_KeepsSingleRejection()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid(), CreatedAt);
        await _app.ConfirmDirectlyAsync(booking.Id, CreatedAt.AddSeconds(1));

        // Act
        await Handler.HandleRejectedAsync(Message(booking.Id, booking.EventId));
        await Handler.HandleRejectedAsync(Message(booking.Id, booking.EventId));

        // Assert
        var stored = await _app.GetBookingAsync(booking.Id);
        Assert.Equal(BookingStatus.Rejected, stored.Status);
        Assert.Equal(Now.UtcDateTime, stored.ProcessedAt);
    }

    [Fact]
    public async Task HandleRejected_CancelledBooking_LeavesItCancelled()
    {
        // Arrange
        var booking = await _app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid(), CreatedAt);
        await _app.CancelDirectlyAsync(booking.Id, CreatedAt.AddSeconds(1));

        // Act
        await Handler.HandleRejectedAsync(Message(booking.Id, booking.EventId));

        // Assert
        Assert.Equal(BookingStatus.Cancelled, (await _app.GetBookingAsync(booking.Id)).Status);
    }

    [Fact]
    public async Task HandleRejected_UnknownBooking_IsIgnored()
    {
        // Act
        await Handler.HandleRejectedAsync(Message(Guid.NewGuid(), Guid.NewGuid()));

        // Assert
        // Nothing to assert beyond "does not throw".
        Assert.True(true);
    }

    private static BookingRejected Message(Guid bookingId, Guid eventId) =>
        new(bookingId, eventId, "No available seats for this event.", Now.UtcDateTime);
}
