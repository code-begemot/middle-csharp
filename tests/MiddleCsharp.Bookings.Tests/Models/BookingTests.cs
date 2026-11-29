using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Bookings.Domain.Exceptions;

namespace MiddleCsharp.Bookings.Tests.Models;

public class BookingTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTime CreatedAt = new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ProcessedAt = new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    [Fact]
    public void CreatePending_InitializesPendingBooking()
    {
        // Act
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Assert
        Assert.NotEqual(Guid.Empty, booking.Id);
        Assert.Equal(EventId, booking.EventId);
        Assert.Equal(UserId, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(CreatedAt, booking.CreatedAt);
        Assert.Null(booking.ProcessedAt);
    }

    [Fact]
    public void CreatePending_EmptyEventId_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => Booking.CreatePending(Guid.Empty, UserId, CreatedAt));
    }

    [Fact]
    public void CreatePending_EmptyUserId_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => Booking.CreatePending(EventId, Guid.Empty, CreatedAt));
    }

    [Fact]
    public void CreatePending_DefaultCreatedAt_Throws()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => Booking.CreatePending(EventId, UserId, default));
    }

    [Fact]
    public void Confirm_SetsStatusAndProcessedAt()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Act
        booking.Confirm(ProcessedAt);

        // Assert
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public void Reject_SetsStatusAndProcessedAt()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Act
        booking.Reject(ProcessedAt);

        // Assert
        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public void Confirm_WhenAlreadyProcessed_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Confirm(ProcessedAt);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => booking.Confirm(ProcessedAt));
    }

    [Fact]
    public void Confirm_DefaultProcessedAt_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Act & Assert
        Assert.Throws<ArgumentException>(() => booking.Confirm(default));
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Null(booking.ProcessedAt);
    }

    [Fact]
    public void Reject_AfterConfirmation_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Confirm(ProcessedAt);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => booking.Reject(ProcessedAt));
    }

    [Fact]
    public void Cancel_PendingBooking_SetsCancelledStatusAndCancelledAt()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Act
        booking.Cancel(ProcessedAt);

        // Assert
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(ProcessedAt, booking.CancelledAt);
        Assert.Null(booking.ProcessedAt);
    }

    [Fact]
    public void Cancel_ConfirmedBooking_KeepsProcessedAtAndSetsCancelledAt()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Confirm(ProcessedAt);
        var cancelledAt = ProcessedAt.AddMinutes(1);

        // Act
        booking.Cancel(cancelledAt);

        // Assert
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
        Assert.Equal(cancelledAt, booking.CancelledAt);
    }

    [Fact]
    public void Cancel_WhenAlreadyCancelled_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Cancel(ProcessedAt);

        // Act & Assert
        Assert.Throws<BookingAlreadyCancelledException>(
            () => booking.Cancel(ProcessedAt.AddMinutes(1)));
    }

    [Fact]
    public void Cancel_RejectedBooking_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Reject(ProcessedAt);

        // Act & Assert
        Assert.Throws<BookingNotCancellableException>(
            () => booking.Cancel(ProcessedAt.AddMinutes(1)));
    }

    [Fact]
    public void Cancel_DefaultCancelledAt_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);

        // Act & Assert
        Assert.Throws<ArgumentException>(() => booking.Cancel(default));
        Assert.Equal(BookingStatus.Pending, booking.Status);
    }

    [Fact]
    public void Confirm_AfterCancellation_Throws()
    {
        // Arrange
        var booking = Booking.CreatePending(EventId, UserId, CreatedAt);
        booking.Cancel(ProcessedAt);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => booking.Confirm(ProcessedAt.AddMinutes(1)));
    }
}
