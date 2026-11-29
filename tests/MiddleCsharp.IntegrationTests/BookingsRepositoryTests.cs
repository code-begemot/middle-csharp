using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Bookings.Domain.Enums;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingsRepositoryTests : BookingsRepositoryTestBase
{
    private static readonly DateTime CreatedAt =
        new(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc);

    public BookingsRepositoryTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task AddAsync_ThenGetById_ReturnsPendingBooking()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Act
        var booking = await AddPendingBookingAsync(eventId, userId);

        // Assert
        var stored = await Bookings.GetByIdAsync(booking.Id);
        Assert.NotNull(stored);
        Assert.Equal(eventId, stored.EventId);
        Assert.Equal(userId, stored.UserId);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Equal(CreatedAt, stored.CreatedAt);
        Assert.Null(stored.ProcessedAt);
    }

    [Fact]
    public async Task AddAsync_ArbitraryEventAndUserIds_AreAccepted()
    {
        // Bookings has no foreign keys to the Events or Users databases.
        var booking = await AddPendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.NotEqual(Guid.Empty, booking.Id);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        Assert.Null(await Bookings.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotTrackEntity()
    {
        // Arrange
        var booking = await AddPendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var fetched = await Bookings.GetByIdAsync(booking.Id);
        Assert.NotNull(fetched);

        // Act
        fetched.Confirm(CreatedAt.AddSeconds(5));
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var stored = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        Assert.Equal(BookingStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_PersistsConfirmation()
    {
        // Arrange
        var booking = await AddPendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var processedAt = CreatedAt.AddSeconds(5);

        // Act
        var stored = await Bookings.GetByIdForUpdateAsync(booking.Id);
        Assert.NotNull(stored);
        stored.Confirm(processedAt);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var updated = await context.Bookings
            .AsNoTracking()
            .SingleAsync(found => found.Id == booking.Id);
        Assert.Equal(BookingStatus.Confirmed, updated.Status);
        Assert.Equal(processedAt, updated.ProcessedAt);
    }

    [Fact]
    public async Task CountActiveByUserAsync_CountsPendingAndConfirmedOnly()
    {
        // Arrange
        var userId = Guid.NewGuid();
        await AddPendingBookingAsync(Guid.NewGuid(), userId);

        var confirmed = await AddPendingBookingAsync(Guid.NewGuid(), userId);
        var tracked = await Bookings.GetByIdForUpdateAsync(confirmed.Id);
        Assert.NotNull(tracked);
        tracked.Confirm(CreatedAt.AddSeconds(5));
        await UnitOfWork.SaveChangesAsync();

        var cancelled = await AddPendingBookingAsync(Guid.NewGuid(), userId);
        var cancelledTracked = await Bookings.GetByIdForUpdateAsync(cancelled.Id);
        Assert.NotNull(cancelledTracked);
        cancelledTracked.Cancel(CreatedAt.AddSeconds(5));
        await UnitOfWork.SaveChangesAsync();

        // Act
        var active = await Bookings.CountActiveByUserAsync(userId);

        // Assert
        Assert.Equal(2, active);
    }

    [Fact]
    public async Task GetPendingIdsAsync_ReturnsOnlyPendingInOrder()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var first = await AddPendingBookingAsync(Guid.NewGuid(), userId, CreatedAt);
        var second = await AddPendingBookingAsync(Guid.NewGuid(), userId, CreatedAt.AddMinutes(2));
        var confirmed = await AddPendingBookingAsync(Guid.NewGuid(), userId, CreatedAt.AddMinutes(1));

        var tracked = await Bookings.GetByIdForUpdateAsync(confirmed.Id);
        Assert.NotNull(tracked);
        tracked.Confirm(CreatedAt.AddMinutes(5));
        await UnitOfWork.SaveChangesAsync();

        // Act
        var pending = await Bookings.GetPendingIdsAsync();

        // Assert
        Assert.Equal(new[] { first.Id, second.Id }, pending);
    }
}
