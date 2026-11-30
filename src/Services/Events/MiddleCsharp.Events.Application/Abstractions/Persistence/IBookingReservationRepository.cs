using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Application.Abstractions.Persistence;

public interface IBookingReservationRepository
{
    /// <summary>
    /// Returns the reservation as a tracked entity so later changes are persisted by
    /// <c>SaveChangesAsync</c>. This does not take a database row lock.
    /// </summary>
    Task<BookingReservation?> GetTrackedByIdAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        BookingReservation reservation,
        CancellationToken cancellationToken = default);
}
