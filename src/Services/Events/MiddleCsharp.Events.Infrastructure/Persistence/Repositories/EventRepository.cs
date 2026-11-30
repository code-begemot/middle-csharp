using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Infrastructure.Persistence.Repositories;

internal sealed class EventRepository : IEventRepository
{
    private readonly EventsDbContext _context;

    public EventRepository(EventsDbContext context)
    {
        _context = context;
    }

    public async Task<Event?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _context.Events
            .AsNoTracking()
            .SingleOrDefaultAsync(stored => stored.Id == id, cancellationToken);

    public async Task<Event?> GetTrackedByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await _context.Events
            .SingleOrDefaultAsync(stored => stored.Id == id, cancellationToken);

    public async Task<PaginatedResult<Event>> GetPageAsync(
        EventFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Event> query = _context.Events.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Title))
        {
            var title = filter.Title.Trim().ToLower();
            query = query.Where(evt => evt.Title.ToLower().Contains(title));
        }

        if (filter.From.HasValue)
        {
            var from = filter.From.Value;
            query = query.Where(evt => evt.StartAt >= from);
        }

        if (filter.To.HasValue)
        {
            var to = filter.To.Value;
            query = query.Where(evt => evt.EndAt <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var skip = ((long)page - 1) * pageSize;

        var items = skip >= totalCount
            ? new List<Event>()
            : await query
                .OrderBy(evt => evt.StartAt)
                .ThenBy(evt => evt.Id)
                .Skip((int)skip)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PaginatedResult<Event>
        {
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            Items = items
        };
    }

    public async Task<IReadOnlyList<Event>> GetTopByOccupancyAsync(
        int count,
        CancellationToken cancellationToken = default)
    {
        if (count <= 0)
        {
            return Array.Empty<Event>();
        }

        return await _context.Events
            .AsNoTracking()
            .Where(evt => evt.TotalSeats > 0)
            .OrderByDescending(
                evt => (double)(evt.TotalSeats - evt.AvailableSeats) / evt.TotalSeats)
            .ThenBy(evt => evt.StartAt)
            .ThenBy(evt => evt.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Event newEvent, CancellationToken cancellationToken = default)
    {
        await _context.Events.AddAsync(newEvent, cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var stored = await _context.Events
            .SingleOrDefaultAsync(evt => evt.Id == id, cancellationToken);

        if (stored is null)
        {
            return false;
        }

        _context.Events.Remove(stored);
        return true;
    }
}
