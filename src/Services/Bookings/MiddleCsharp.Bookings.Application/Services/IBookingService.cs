using MiddleCsharp.Bookings.Application.DTOs;

namespace MiddleCsharp.Bookings.Application.Services;

public interface IBookingService
{
    Task<BookingInfo> CreateBookingAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<BookingInfo> GetBookingByIdAsync(
        Guid bookingId,
        Guid requestingUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default);

    Task CancelBookingAsync(
        Guid bookingId,
        Guid requestingUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default);
}
