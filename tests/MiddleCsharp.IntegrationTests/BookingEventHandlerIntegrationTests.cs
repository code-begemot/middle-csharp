using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Domain.Enums;
using MiddleCsharp.Events.Infrastructure.Persistence.Repositories;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingEventHandlerIntegrationTests : EventsRepositoryTestBase
{
    private readonly RecordingPublisher _publisher = new();

    public BookingEventHandlerIntegrationTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task HandleConfirmed_UnknownEvent_PersistsRejectionAndPublishesIt()
    {
        // Arrange
        var handler = CreateHandler();
        var bookingId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var message = new BookingConfirmed(bookingId, eventId, Guid.NewGuid(), 1, DateTime.UtcNow);

        // Act
        await handler.HandleConfirmedAsync(message);

        // Assert
        await using var context = CreateContext();
        var reservation = await context.BookingReservations
            .AsNoTracking()
            .SingleAsync(item => item.BookingId == bookingId);

        Assert.Equal(BookingReservationStatus.Rejected, reservation.Status);
        Assert.Equal(eventId, reservation.EventId);

        var rejection = Assert.Single(_publisher.Messages);
        Assert.Equal(bookingId, rejection.BookingId);
        Assert.Equal(eventId, rejection.EventId);
    }

    [Fact]
    public async Task HandleConfirmed_DuplicateMessage_DecrementsSeatsOnce()
    {
        // Arrange
        var created = await AddEventAsync(totalSeats: 2);
        var handler = CreateHandler();
        var bookingId = Guid.NewGuid();
        var message = new BookingConfirmed(bookingId, created.Id, Guid.NewGuid(), 1, DateTime.UtcNow);

        // Act
        await handler.HandleConfirmedAsync(message);
        await handler.HandleConfirmedAsync(message);

        // Assert
        await using var context = CreateContext();
        var stored = await context.Events
            .AsNoTracking()
            .SingleAsync(item => item.Id == created.Id);

        Assert.Equal(1, stored.AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_BeforeConfirmed_PersistsTombstoneAndIgnoresLateConfirmation()
    {
        // Arrange: cancellation and confirmation arrive from different topics.
        var created = await AddEventAsync(totalSeats: 1);
        var handler = CreateHandler();
        var bookingId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Act
        await handler.HandleCancelledAsync(
            new BookingCancelled(bookingId, created.Id, userId, 1, DateTime.UtcNow));
        await handler.HandleConfirmedAsync(
            new BookingConfirmed(bookingId, created.Id, userId, 1, DateTime.UtcNow));

        // Assert
        await using var context = CreateContext();
        var reservation = await context.BookingReservations
            .AsNoTracking()
            .SingleAsync(item => item.BookingId == bookingId);

        Assert.Equal(BookingReservationStatus.Cancelled, reservation.Status);
        Assert.Equal(created.Id, reservation.EventId);

        var stored = await context.Events
            .AsNoTracking()
            .SingleAsync(item => item.Id == created.Id);

        Assert.Equal(1, stored.AvailableSeats);
        Assert.Empty(_publisher.Messages);
    }

    private BookingEventHandler CreateHandler() =>
        new(
            Events,
            new BookingReservationRepository(Context),
            UnitOfWork,
            new SeatReservationLock(),
            _publisher,
            new NullCacheService(),
            TimeProvider.System,
            NullLogger<BookingEventHandler>.Instance);

    private sealed class NullCacheService : ICacheService
    {
        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(default(T?));

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan ttl,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class RecordingPublisher : IBookingRejectedPublisher
    {
        public List<BookingRejected> Messages { get; } = [];

        public Task PublishRejectedAsync(
            BookingRejected message,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
