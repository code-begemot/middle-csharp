using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Application.Abstractions.Persistence;

public interface IBookingReservationRepository
{
    Task<BookingReservation?> GetByIdForUpdateAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        BookingReservation reservation,
        CancellationToken cancellationToken = default);
}
