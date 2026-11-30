using Microsoft.Extensions.Options;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Commands;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Domain.Entities;
using MiddleCsharp.Events.Domain.Exceptions;

namespace MiddleCsharp.Events.Application.Services;

internal sealed class EventService : IEventService
{
    private const int TopEventsCount = 10;

    private readonly IEventRepository _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISeatReservationLock _seatReservationLock;
    private readonly ICacheService _cache;
    private readonly IOptions<CacheOptions> _cacheOptions;

    public EventService(
        IEventRepository events,
        IUnitOfWork unitOfWork,
        ISeatReservationLock seatReservationLock,
        ICacheService cache,
        IOptions<CacheOptions> cacheOptions)
    {
        _events = events;
        _unitOfWork = unitOfWork;
        _seatReservationLock = seatReservationLock;
        _cache = cache;
        _cacheOptions = cacheOptions;
    }

    public async Task<EventResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var cacheKey = EventCacheKeys.ForEvent(id);
        var cached = await _cache.GetAsync<EventResponse>(cacheKey, cancellationToken);

        if (cached is not null)
        {
            return cached;
        }

        var evt = await _events.GetByIdAsync(id, cancellationToken)
            ?? throw new EventNotFoundException(id);
        var response = evt.ToResponse();

        await _cache.SetAsync(
            cacheKey,
            response,
            _cacheOptions.Value.EventTtl,
            cancellationToken);

        return response;
    }

    public async Task<PaginatedResult<EventResponse>> GetAllAsync(
        EventFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            throw new EventValidationException("Page must be greater than 0.");
        }

        if (pageSize < 1 || pageSize > PaginationLimits.MaxPageSize)
        {
            throw new EventValidationException($"PageSize must be between 1 and {PaginationLimits.MaxPageSize}.");
        }

        if (filter.From.HasValue && filter.To.HasValue && filter.From > filter.To)
        {
            throw new EventValidationException("From must be earlier than or equal to To.");
        }

        var result = await _events.GetPageAsync(filter, page, pageSize, cancellationToken);

        return result.ToResponse();
    }

    public async Task<IReadOnlyList<EventResponse>> GetTopAsync(
        CancellationToken cancellationToken = default)
    {
        var cached = await _cache.GetAsync<List<EventResponse>>(
            EventCacheKeys.TopEvents,
            cancellationToken);

        if (cached is not null)
        {
            return cached;
        }

        var events = await _events.GetTopByOccupancyAsync(TopEventsCount, cancellationToken);
        var responses = events.Select(evt => evt.ToResponse()).ToList();

        await _cache.SetAsync(
            EventCacheKeys.TopEvents,
            responses,
            _cacheOptions.Value.TopEventsTtl,
            cancellationToken);

        return responses;
    }

    public async Task<EventResponse> CreateAsync(
        CreateEventCommand command,
        CancellationToken cancellationToken = default)
    {
        var newEvent = new Event(
            command.Title,
            command.Description,
            command.StartAt,
            command.EndAt,
            command.TotalSeats);

        Validate(newEvent);

        await _events.AddAsync(newEvent, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return newEvent.ToResponse();
    }

    public async Task UpdateAsync(
        Guid id,
        UpdateEventCommand command,
        CancellationToken cancellationToken = default)
    {
        ValidateDetails(command.Title, command.Description, command.StartAt, command.EndAt);

        var stored = await _events.GetTrackedByIdAsync(id, cancellationToken)
            ?? throw new EventNotFoundException(id);

        stored.UpdateDetails(
            command.Title,
            command.Description,
            command.StartAt,
            command.EndAt);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The database is committed first; the cache is only an accelerator.
        await InvalidateEventCacheAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var deleted = false;

        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            if (!await _events.RemoveAsync(id, cancellationToken))
            {
                throw new EventNotFoundException(id);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            deleted = true;
        }
        finally
        {
            _seatReservationLock.Release();
        }

        if (deleted)
        {
            await InvalidateEventCacheAsync(id, cancellationToken);
        }
    }

    private Task InvalidateEventCacheAsync(Guid id, CancellationToken cancellationToken) =>
        _cache.RemoveAsync(EventCacheKeys.ForEvent(id), cancellationToken);

    private static void Validate(Event evt)
    {
        ValidateDetails(evt.Title, evt.Description, evt.StartAt, evt.EndAt);

        if (evt.TotalSeats <= 0)
        {
            throw new EventValidationException("TotalSeats must be greater than 0.");
        }
    }

    private static void ValidateDetails(
        string title,
        string? description,
        DateTime startAt,
        DateTime endAt)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new EventValidationException("Title is required.");
        }

        if (title.Length > EventConstraints.TitleMaxLength)
        {
            throw new EventValidationException(
                $"Title must be at most {EventConstraints.TitleMaxLength} characters long.");
        }

        if (description?.Length > EventConstraints.DescriptionMaxLength)
        {
            throw new EventValidationException(
                $"Description must be at most {EventConstraints.DescriptionMaxLength} characters long.");
        }

        if (startAt == default)
        {
            throw new EventValidationException("StartAt is required.");
        }

        if (endAt == default)
        {
            throw new EventValidationException("EndAt is required.");
        }

        if (endAt <= startAt)
        {
            throw new EventValidationException("EndAt must be later than StartAt.");
        }
    }
}
