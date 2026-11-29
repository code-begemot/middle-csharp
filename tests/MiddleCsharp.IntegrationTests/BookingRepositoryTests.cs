using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingRepositoryTests : RepositoryTestBase
{
    private static readonly DateTime CreatedAt =
        new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);

    public BookingRepositoryTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task AddAsync_ThenGetById_ReturnsPendingBooking()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var user = await AddUserAsync();

        // Act
        var booking = await AddPendingBookingAsync(createdEvent.Id, user.Id);

        // Assert
        var stored = await Bookings.GetByIdAsync(booking.Id);
        Assert.NotNull(stored);
        Assert.Equal(createdEvent.Id, stored.EventId);
        Assert.Equal(user.Id, stored.UserId);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Equal(CreatedAt, stored.CreatedAt);
        Assert.Null(stored.ProcessedAt);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        // Act
        var stored = await Bookings.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(stored);
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotTrackEntity()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);
        var fetched = await Bookings.GetByIdAsync(booking.Id);
        Assert.NotNull(fetched);

        // Act
        fetched.Confirm(new DateTime(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc));
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var stored = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Null(stored.ProcessedAt);
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_DoesNotLoadEvent()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);
        Context.ChangeTracker.Clear();

        // Act
        var stored = await Bookings.GetByIdForUpdateAsync(booking.Id);

        // Assert
        Assert.NotNull(stored);
        Assert.Null(stored.Event);
    }

    [Fact]
    public async Task GetByIdWithEventForUpdateAsync_IncludesEvent_WhenEventIsNotTracked()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);
        Context.ChangeTracker.Clear();

        // Act
        var stored = await Bookings.GetByIdWithEventForUpdateAsync(booking.Id);

        // Assert
        Assert.NotNull(stored);
        Assert.NotNull(stored.Event);
        Assert.Equal(createdEvent.Id, stored.Event.Id);
    }

    [Fact]
    public async Task GetPendingIdsAsync_ReturnsOnlyPendingInOrder()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var first = await AddPendingBookingAsync(
            createdEvent.Id,
            new DateTime(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc));
        var second = await AddPendingBookingAsync(
            createdEvent.Id,
            new DateTime(2025, 1, 10, 10, 2, 0, DateTimeKind.Utc));
        var confirmed = await AddPendingBookingAsync(
            createdEvent.Id,
            new DateTime(2025, 1, 10, 10, 1, 0, DateTimeKind.Utc));

        var tracked = await Bookings.GetByIdForUpdateAsync(confirmed.Id);
        Assert.NotNull(tracked);
        tracked.Confirm(new DateTime(2025, 1, 10, 10, 5, 0, DateTimeKind.Utc));
        await UnitOfWork.SaveChangesAsync();

        // Act
        var pendingIds = await Bookings.GetPendingIdsAsync();

        // Assert
        Assert.Equal(new[] { first.Id, second.Id }, pendingIds);
    }

    [Fact]
    public async Task GetPendingIdsAsync_NoPendingBookings_ReturnsEmpty()
    {
        // Act
        var pendingIds = await Bookings.GetPendingIdsAsync();

        // Assert
        Assert.Empty(pendingIds);
    }

    [Fact]
    public async Task CountActiveByUserAsync_CountsOnlyPendingAndConfirmed()
    {
        // Arrange
        var createdEvent = await AddEventAsync(totalSeats: 10);
        var user = await AddUserAsync();
        var otherUser = await AddUserAsync();

        await AddPendingBookingAsync(createdEvent.Id, user.Id);

        var confirmed = await AddPendingBookingAsync(createdEvent.Id, user.Id);
        var trackedConfirmed = await Bookings.GetByIdForUpdateAsync(confirmed.Id);
        Assert.NotNull(trackedConfirmed);
        trackedConfirmed.Confirm(CreatedAt.AddMinutes(1));

        var cancelled = await AddPendingBookingAsync(createdEvent.Id, user.Id);
        var trackedCancelled = await Bookings.GetByIdForUpdateAsync(cancelled.Id);
        Assert.NotNull(trackedCancelled);
        trackedCancelled.Cancel(CreatedAt.AddMinutes(2));

        var rejected = await AddPendingBookingAsync(createdEvent.Id, user.Id);
        var trackedRejected = await Bookings.GetByIdForUpdateAsync(rejected.Id);
        Assert.NotNull(trackedRejected);
        trackedRejected.Reject(CreatedAt.AddMinutes(3));

        await AddPendingBookingAsync(createdEvent.Id, otherUser.Id);
        await UnitOfWork.SaveChangesAsync();

        // Act
        var active = await Bookings.CountActiveByUserAsync(user.Id);

        // Assert
        Assert.Equal(2, active);
        Assert.Equal(1, await Bookings.CountActiveByUserAsync(otherUser.Id));
    }

    [Fact]
    public async Task AddAsync_ReservedSeatsAndBooking_AreSavedTogether()
    {
        // Arrange
        var createdEvent = await AddEventAsync(totalSeats: 1);
        var user = await AddUserAsync();
        var storedEvent = await Events.GetByIdForUpdateAsync(createdEvent.Id);
        Assert.NotNull(storedEvent);
        Assert.True(storedEvent.TryReserveSeats());

        // Act
        var booking = Booking.CreatePending(storedEvent.Id, user.Id, CreatedAt);
        await Bookings.AddAsync(booking);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var eventAfterBooking = await context.Events
            .AsNoTracking()
            .SingleAsync(evt => evt.Id == createdEvent.Id);
        Assert.Equal(0, eventAfterBooking.AvailableSeats);
        Assert.True(await context.Bookings.AnyAsync(found => found.Id == booking.Id));
    }

    [Fact]
    public async Task AddAsync_UnknownEvent_ThrowsForeignKeyViolation()
    {
        // Arrange
        var user = await AddUserAsync();
        var booking = Booking.CreatePending(Guid.NewGuid(), user.Id, CreatedAt);

        // Act
        await Bookings.AddAsync(booking);

        // Assert
        await Assert.ThrowsAsync<DbUpdateException>(() => UnitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task AddAsync_UnknownUser_ThrowsForeignKeyViolation()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = Booking.CreatePending(createdEvent.Id, Guid.NewGuid(), CreatedAt);

        // Act
        await Bookings.AddAsync(booking);

        // Assert
        await Assert.ThrowsAsync<DbUpdateException>(() => UnitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task ConfirmAndSave_PersistsStatusAndProcessedAt()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);
        var processedAt = new DateTime(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

        // Act
        var stored = await Bookings.GetByIdForUpdateAsync(booking.Id);
        Assert.NotNull(stored);
        stored.Confirm(processedAt);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var confirmed = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        Assert.Equal(BookingStatus.Confirmed, confirmed.Status);
        Assert.Equal(processedAt, confirmed.ProcessedAt);
    }

    [Fact]
    public async Task CancelAndSave_PersistsCancelledStatusAndCancelledAt()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);
        var cancelledAt = new DateTime(2025, 1, 10, 10, 0, 7, DateTimeKind.Utc);

        // Act
        var stored = await Bookings.GetByIdWithEventForUpdateAsync(booking.Id);
        Assert.NotNull(stored);
        stored.Cancel(cancelledAt);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var cancelled = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal(cancelledAt, cancelled.CancelledAt);
        Assert.Null(cancelled.ProcessedAt);
    }

    [Fact]
    public async Task RejectAndReleaseSeat_PersistsStatusAndSeat()
    {
        // Arrange
        var createdEvent = await AddEventAsync(totalSeats: 2);
        var user = await AddUserAsync();
        var storedEvent = await Events.GetByIdForUpdateAsync(createdEvent.Id);
        Assert.NotNull(storedEvent);
        Assert.True(storedEvent.TryReserveSeats());

        var booking = Booking.CreatePending(storedEvent.Id, user.Id, CreatedAt);
        await Bookings.AddAsync(booking);
        await UnitOfWork.SaveChangesAsync();

        var processedAt = new DateTime(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);
        Context.ChangeTracker.Clear();

        // Act
        var storedBooking = await Bookings.GetByIdWithEventForUpdateAsync(booking.Id);
        Assert.NotNull(storedBooking);
        Assert.NotNull(storedBooking.Event);
        storedBooking.Reject(processedAt);
        storedBooking.Event.ReleaseSeats();
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var rejected = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        var eventAfterRejection = await context.Events
            .AsNoTracking()
            .SingleAsync(evt => evt.Id == createdEvent.Id);

        Assert.Equal(BookingStatus.Rejected, rejected.Status);
        Assert.Equal(processedAt, rejected.ProcessedAt);
        Assert.Equal(2, eventAfterRejection.AvailableSeats);
    }
}
