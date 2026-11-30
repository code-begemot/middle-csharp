using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Application.Abstractions.Persistence;

public interface IEventRepository
{
    Task<Event?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the event as a tracked entity so later changes are persisted by
    /// <c>SaveChangesAsync</c>. This does not take a database row lock.
    /// </summary>
    Task<Event?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PaginatedResult<Event>> GetPageAsync(
        EventFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Event>> GetTopByOccupancyAsync(
        int count,
        CancellationToken cancellationToken = default);

    Task AddAsync(Event newEvent, CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default);
}
