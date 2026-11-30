using Microsoft.Extensions.Options;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Commands;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Application.Services;
using MiddleCsharp.Events.Domain.Entities;
using MiddleCsharp.Events.Domain.Exceptions;
using MiddleCsharp.Events.Tests.Caching;

namespace MiddleCsharp.Events.Tests.Services;

public class EventServiceCacheTests
{
    private readonly List<string> _journal = [];
    private readonly FakeCacheService _cache;
    private readonly SpyEventRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly CacheOptions _options = new()
    {
        EventTtl = TimeSpan.FromMinutes(2),
        TopEventsTtl = TimeSpan.FromSeconds(30)
    };

    private readonly EventService _service;

    public EventServiceCacheTests()
    {
        _cache = new FakeCacheService(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal);
        _service = new EventService(
            _repository,
            _unitOfWork,
            new SeatReservationLock(),
            _cache,
            Options.Create(_options));
    }

    [Fact]
    public async Task GetById_CacheHit_ReturnsCachedEventWithoutRepositoryCall()
    {
        // Arrange
        var id = Guid.NewGuid();
        var cached = NewResponse(id, "Cached event");
        _cache.Preload(EventCacheKeys.ForEvent(id), cached);

        // Act
        var result = await _service.GetByIdAsync(id);

        // Assert
        Assert.Same(cached, result);
        Assert.Equal(0, _repository.GetByIdCalls);
        Assert.Empty(_cache.Sets);
    }

    [Fact]
    public async Task GetById_CacheMiss_ReadsRepositoryAndCachesWithEventTtl()
    {
        // Arrange
        var stored = NewEvent("Stored event");
        _repository.Add(stored);

        // Act
        var result = await _service.GetByIdAsync(stored.Id);

        // Assert
        Assert.Equal(stored.Id, result.Id);
        Assert.Equal("Stored event", result.Title);
        Assert.Equal(1, _repository.GetByIdCalls);

        var set = Assert.Single(_cache.Sets);
        Assert.Equal(EventCacheKeys.ForEvent(stored.Id), set.Key);
        Assert.Equal(_options.EventTtl, set.Ttl);
        Assert.IsType<EventResponse>(set.Value);
    }

    [Fact]
    public async Task GetById_UnknownEvent_ThrowsAndDoesNotCache()
    {
        // Act
        var exception = await Record.ExceptionAsync(
            () => _service.GetByIdAsync(Guid.NewGuid()));

        // Assert
        Assert.IsType<EventNotFoundException>(exception);
        Assert.Empty(_cache.Sets);
    }

    [Fact]
    public async Task Update_InvalidatesEventCacheAfterDatabaseSave()
    {
        // Arrange
        var stored = NewEvent();
        _repository.Add(stored);
        _journal.Clear();

        // Act
        await _service.UpdateAsync(
            stored.Id,
            new UpdateEventCommand(
                "Updated",
                "Updated description",
                stored.StartAt,
                stored.EndAt));

        // Assert
        Assert.Equal(
            new[] { "db:save", $"cache:remove:{EventCacheKeys.ForEvent(stored.Id)}" },
            _journal);
        Assert.Contains(EventCacheKeys.ForEvent(stored.Id), _cache.RemovedKeys);
    }

    [Fact]
    public async Task Delete_InvalidatesEventCacheAfterDatabaseSave()
    {
        // Arrange
        var stored = NewEvent();
        _repository.Add(stored);
        _journal.Clear();

        // Act
        await _service.DeleteAsync(stored.Id);

        // Assert
        Assert.Equal(
            new[] { "db:save", $"cache:remove:{EventCacheKeys.ForEvent(stored.Id)}" },
            _journal);
        Assert.Contains(EventCacheKeys.ForEvent(stored.Id), _cache.RemovedKeys);
        Assert.Null(_repository.Find(stored.Id));
    }

    [Fact]
    public async Task GetTop_CacheHit_ReturnsCachedListWithoutRepositoryCall()
    {
        // Arrange
        var cached = new List<EventResponse>
        {
            NewResponse(Guid.NewGuid(), "First"),
            NewResponse(Guid.NewGuid(), "Second")
        };
        _cache.Preload(EventCacheKeys.TopEvents, cached);

        // Act
        var result = await _service.GetTopAsync();

        // Assert
        Assert.Same(cached, result);
        Assert.Equal(0, _repository.GetTopCalls);
        Assert.Empty(_cache.Sets);
    }

    [Fact]
    public async Task GetTop_CacheMiss_ReadsRepositoryAndCachesWithTopTtl()
    {
        // Arrange
        _repository.TopResult =
        [
            NewEvent("First"),
            NewEvent("Second")
        ];

        // Act
        var result = await _service.GetTopAsync();

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("First", result[0].Title);
        Assert.Equal("Second", result[1].Title);
        Assert.Equal(1, _repository.GetTopCalls);
        Assert.Equal(10, _repository.LastTopCount);

        var set = Assert.Single(_cache.Sets);
        Assert.Equal(EventCacheKeys.TopEvents, set.Key);
        Assert.Equal(_options.TopEventsTtl, set.Ttl);
        Assert.IsType<List<EventResponse>>(set.Value);
    }

    private static Event NewEvent(string title = "Meeting", int totalSeats = 10)
    {
        var start = new DateTime(2030, 1, 10, 10, 0, 0);

        return new Event(title, "Sprint planning", start, start.AddHours(1), totalSeats);
    }

    private static EventResponse NewResponse(Guid id, string title) => new()
    {
        Id = id,
        Title = title,
        Description = "Sprint planning",
        StartAt = new DateTime(2030, 1, 10, 10, 0, 0),
        EndAt = new DateTime(2030, 1, 10, 11, 0, 0),
        TotalSeats = 10,
        AvailableSeats = 5
    };
}
