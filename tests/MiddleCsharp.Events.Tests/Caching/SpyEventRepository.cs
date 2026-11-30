using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Tests.Caching;

internal sealed class SpyEventRepository : IEventRepository
{
    private readonly Dictionary<Guid, Event> _events = new();

    public int GetByIdCalls { get; private set; }

    public int GetTrackedByIdCalls { get; private set; }

    public int GetTopCalls { get; private set; }

    public int? LastTopCount { get; private set; }

    public int AddCalls { get; private set; }

    public int RemoveCalls { get; private set; }

    public IReadOnlyList<Event> TopResult { get; set; } = Array.Empty<Event>();

    public void Add(Event evt) => _events[evt.Id] = evt;

    public Event? Find(Guid id) => _events.GetValueOrDefault(id);

    public Task<Event?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        GetByIdCalls++;
        return Task.FromResult(_events.GetValueOrDefault(id));
    }

    public Task<Event?> GetTrackedByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        GetTrackedByIdCalls++;
        return Task.FromResult(_events.GetValueOrDefault(id));
    }

    public Task<PaginatedResult<Event>> GetPageAsync(
        EventFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PaginatedResult<Event>
        {
            TotalCount = _events.Count,
            Page = page,
            PageSize = pageSize,
            Items = _events.Values.ToList()
        });

    public Task<IReadOnlyList<Event>> GetTopByOccupancyAsync(
        int count,
        CancellationToken cancellationToken = default)
    {
        GetTopCalls++;
        LastTopCount = count;

        return Task.FromResult<IReadOnlyList<Event>>(TopResult.Take(count).ToList());
    }

    public Task AddAsync(Event newEvent, CancellationToken cancellationToken = default)
    {
        AddCalls++;
        _events[newEvent.Id] = newEvent;
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RemoveCalls++;
        return Task.FromResult(_events.Remove(id));
    }
}
