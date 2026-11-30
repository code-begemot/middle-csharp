using MiddleCsharp.Bookings.Domain.Entities;

namespace MiddleCsharp.Bookings.Application.Abstractions.Persistence;

public interface IBookingRepository
{
    Task<Booking?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the booking as a tracked entity so later changes are persisted by
    /// <c>SaveChangesAsync</c>. This does not take a database row lock.
    /// </summary>
    Task<Booking?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<int> CountActiveByUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetPendingIdsAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Booking booking, CancellationToken cancellationToken = default);
}
