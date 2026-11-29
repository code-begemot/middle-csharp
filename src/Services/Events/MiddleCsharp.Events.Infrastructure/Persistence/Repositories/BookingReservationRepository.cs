using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Infrastructure.Persistence.Repositories;

internal sealed class BookingReservationRepository : IBookingReservationRepository
{
    private readonly EventsDbContext _context;

    public BookingReservationRepository(EventsDbContext context)
    {
        _context = context;
    }

    public async Task<BookingReservation?> GetByIdForUpdateAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default) =>
        await _context.BookingReservations
            .SingleOrDefaultAsync(reservation => reservation.BookingId == bookingId, cancellationToken);

    public async Task AddAsync(
        BookingReservation reservation,
        CancellationToken cancellationToken = default) =>
        await _context.BookingReservations.AddAsync(reservation, cancellationToken);
}
