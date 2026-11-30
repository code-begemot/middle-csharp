using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;
using MiddleCsharp.Events.Tests.Caching;

namespace MiddleCsharp.Events.Tests.Messaging;

public class BookingEventHandlerCacheTests : IDisposable
{
    private readonly FakeCacheService _cache = new();
    private readonly TestApplication _app;

    public BookingEventHandlerCacheTests()
    {
        _app = new TestApplication(cache: _cache);
    }

    private IEventService EventService => _app.Get<IEventService>();
    private IBookingEventHandler Handler => _app.Get<IBookingEventHandler>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task HandleConfirmed_AppliedBooking_InvalidatesEventCache()
    {
        // Arrange
        var created = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));
        _cache.RemovedKeys.Clear();

        // Act
        await Handler.HandleConfirmedAsync(
            new BookingConfirmed(
                Guid.NewGuid(),
                created.Id,
                Guid.NewGuid(),
                1,
                DateTime.UtcNow));

        // Assert
        Assert.Contains(EventCacheKeys.ForEvent(created.Id), _cache.RemovedKeys);
    }

    [Fact]
    public async Task HandleCancelled_ReleasedSeats_InvalidatesEventCache()
    {
        // Arrange
        var created = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();

        await Handler.HandleConfirmedAsync(
            new BookingConfirmed(
                bookingId,
                created.Id,
                Guid.NewGuid(),
                1,
                DateTime.UtcNow));

        _cache.RemovedKeys.Clear();

        // Act
        await Handler.HandleCancelledAsync(
            new BookingCancelled(
                bookingId,
                created.Id,
                Guid.NewGuid(),
                1,
                DateTime.UtcNow));

        // Assert
        Assert.Contains(EventCacheKeys.ForEvent(created.Id), _cache.RemovedKeys);
    }

    [Fact]
    public async Task HandleConfirmed_DuplicateMessage_DoesNotInvalidateCacheAgain()
    {
        // Arrange
        var created = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();
        var message = new BookingConfirmed(
            bookingId,
            created.Id,
            Guid.NewGuid(),
            1,
            DateTime.UtcNow);

        await Handler.HandleConfirmedAsync(message);
        _cache.RemovedKeys.Clear();

        // Act
        await Handler.HandleConfirmedAsync(message);

        // Assert
        Assert.Empty(_cache.RemovedKeys);
    }
}
