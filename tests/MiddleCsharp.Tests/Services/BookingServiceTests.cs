using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Application.Services;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;
using MiddleCsharp.Infrastructure.Persistence;

namespace MiddleCsharp.Tests.Services;

public class BookingServiceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTime ProcessedAt =
        new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    private readonly TestApplication _app = new(new FixedTimeProvider(Now));

    private User _user = null!;

    private IEventService EventService => _app.Get<IEventService>();
    private IBookingService BookingService => _app.Get<IBookingService>();

    public async Task InitializeAsync() => _user = await _app.CreateUserAsync();

    public Task DisposeAsync()
    {
        _app.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task CreateBookingAsync_ExistingEvent_ReturnsPendingBooking()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());

        // Act
        var booking = await BookAsync(createdEvent.Id);

        // Assert
        Assert.NotEqual(Guid.Empty, booking.Id);
        Assert.Equal(createdEvent.Id, booking.EventId);
        Assert.Equal(_user.Id, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(Now.UtcDateTime, booking.CreatedAt);
        Assert.Null(booking.ProcessedAt);
        Assert.Equal(1, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_MultipleBookingsForSameEvent_HaveUniqueIds()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());

        // Act
        var first = await BookAsync(createdEvent.Id);
        var second = await BookAsync(createdEvent.Id);

        // Assert
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_UnknownEvent_ThrowsNotFound()
    {
        // Arrange
        var unknownEventId = Guid.NewGuid();

        // Act
        var exception = await Assert.ThrowsAsync<EventNotFoundException>(
            () => BookAsync(unknownEventId));

        // Assert
        Assert.Equal(unknownEventId, exception.Id);
    }

    [Fact]
    public async Task CreateBookingAsync_DeletedEvent_ThrowsNotFound()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        await EventService.DeleteAsync(createdEvent.Id);

        // Act & Assert
        await Assert.ThrowsAsync<EventNotFoundException>(
            () => BookAsync(createdEvent.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_EventAlreadyStarted_ThrowsEventAlreadyStarted()
    {
        // Arrange
        var pastEvent = await EventService.CreateAsync(TestData.NewCreateCommand(
            startAt: Now.UtcDateTime.AddHours(-2),
            endAt: Now.UtcDateTime.AddHours(-1)));

        // Act
        var exception = await Assert.ThrowsAsync<EventAlreadyStartedException>(
            () => BookAsync(pastEvent.Id));

        // Assert
        Assert.Equal(pastEvent.Id, exception.EventId);
        Assert.Equal(0, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_EventStartingRightNow_ThrowsEventAlreadyStarted()
    {
        // Arrange
        var startingEvent = await EventService.CreateAsync(TestData.NewCreateCommand(
            startAt: Now.UtcDateTime,
            endAt: Now.UtcDateTime.AddHours(1)));

        // Act & Assert
        await Assert.ThrowsAsync<EventAlreadyStartedException>(
            () => BookAsync(startingEvent.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_ActiveBookingLimitReached_ThrowsConflict()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 20));

        for (var i = 0; i < 10; i++)
        {
            await BookAsync(createdEvent.Id);
        }

        // Act
        var exception = await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => BookAsync(createdEvent.Id));

        // Assert
        Assert.Equal(10, exception.Limit);
        Assert.Contains("10", exception.Message);
        Assert.Equal(10, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_ActiveBookingLimit_IsPerUser()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 20));
        var otherUser = await _app.CreateUserAsync();

        for (var i = 0; i < 10; i++)
        {
            await BookAsync(createdEvent.Id);
        }

        await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => BookAsync(createdEvent.Id));

        // Act
        var otherBooking = await BookAsync(createdEvent.Id, otherUser.Id);

        // Assert
        Assert.Equal(otherUser.Id, otherBooking.UserId);
        Assert.Equal(1, await CountActiveAsync(otherUser.Id));
        Assert.Equal(10, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_LimitFromOptions_IsApplied()
    {
        // Arrange
        using var app = new TestApplication(new FixedTimeProvider(Now), maxActiveBookingsPerUser: 2);
        var user = await app.CreateUserAsync();
        var events = app.Get<IEventService>();
        var bookings = app.Get<IBookingService>();
        var createdEvent = await events.CreateAsync(TestData.NewCreateCommand(totalSeats: 5));

        await bookings.CreateBookingAsync(createdEvent.Id, user.Id);
        await bookings.CreateBookingAsync(createdEvent.Id, user.Id);

        // Act
        var exception = await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => bookings.CreateBookingAsync(createdEvent.Id, user.Id));

        // Assert
        Assert.Equal(2, exception.Limit);
        Assert.Contains("2", exception.Message);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ExistingBooking_ReturnsBookingInfo()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);

        // Act
        var booking = await GetAsync(created.Id);

        // Assert
        Assert.Equal(created.Id, booking.Id);
        Assert.Equal(createdEvent.Id, booking.EventId);
        Assert.Equal(_user.Id, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(created.CreatedAt, booking.CreatedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ReflectsConfirmedStatus()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        await ConfirmDirectlyAsync(created.Id);

        // Act
        var booking = await GetAsync(created.Id);

        // Assert
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ReflectsRejectedStatus()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        await RejectDirectlyAsync(created.Id);

        // Act
        var booking = await GetAsync(created.Id);

        // Assert
        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_UnknownId_ThrowsNotFound()
    {
        // Arrange
        var unknownId = Guid.NewGuid();

        // Act
        var exception = await Assert.ThrowsAsync<BookingNotFoundException>(
            () => GetAsync(unknownId));

        // Assert
        Assert.Equal(unknownId, exception.Id);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ForeignBooking_ThrowsAccessDenied()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        var otherUser = await _app.CreateUserAsync();

        // Act
        var exception = await Assert.ThrowsAsync<BookingAccessDeniedException>(
            () => GetAsync(created.Id, otherUser.Id));

        // Assert
        Assert.Equal(created.Id, exception.BookingId);
    }

    [Fact]
    public async Task GetBookingByIdAsync_AdminCanReadForeignBooking()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        var admin = await _app.CreateUserAsync(UserRole.Admin);

        // Act
        var booking = await GetAsync(created.Id, admin.Id, isAdmin: true);

        // Assert
        Assert.Equal(created.Id, booking.Id);
    }

    [Fact]
    public async Task CreateBookingAsync_ExistingEvent_DecrementsAvailableSeats()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await BookAsync(createdEvent.Id);

        // Assert
        var stored = await EventService.GetByIdAsync(createdEvent.Id);
        Assert.Equal(3, stored.TotalSeats);
        Assert.Equal(2, stored.AvailableSeats);
    }

    [Fact]
    public async Task CreateBookingAsync_UpToSeatLimit_SucceedsAndThenReturnsConflict()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));

        // Act
        var bookings = new List<BookingInfo>();
        var availableSeatsAfterEachBooking = new List<int>();

        for (var i = 0; i < 3; i++)
        {
            bookings.Add(await BookAsync(createdEvent.Id));
            availableSeatsAfterEachBooking.Add(
                (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
        }

        // Assert
        Assert.Equal(new[] { 2, 1, 0 }, availableSeatsAfterEachBooking);
        Assert.Equal(3, bookings.Select(booking => booking.Id).Distinct().Count());
        Assert.Equal(0, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
        Assert.Equal(3, await CountActiveAsync(_user.Id));

        await Assert.ThrowsAsync<NoAvailableSeatsException>(
            () => BookAsync(createdEvent.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_NoSeatsLeft_ThrowsNoAvailableSeats()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 1));
        await BookAsync(createdEvent.Id);

        // Act
        var exception = await Assert.ThrowsAsync<NoAvailableSeatsException>(
            () => BookAsync(createdEvent.Id));

        // Assert
        Assert.Equal("No available seats for this event", exception.Message);
        Assert.Equal(1, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_ConcurrentRequests_DoesNotOverbook()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 5));

        // Act
        var results = await Task.WhenAll(
            Enumerable.Range(0, 20)
                .Select(_ => Task.Run(() => TryBookAsync(createdEvent.Id, _user.Id))));

        // Assert
        Assert.Equal(5, results.Count(succeeded => succeeded));
        Assert.Equal(15, results.Count(succeeded => !succeeded));
        Assert.Equal(0, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
        Assert.Equal(5, await CountActiveAsync(_user.Id));
    }

    [Fact]
    public async Task CreateBookingAsync_ConcurrentRequestsWithEnoughSeats_HaveUniqueIds()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 10));

        // Act
        var bookings = await Task.WhenAll(
            Enumerable.Range(0, 10)
                .Select(_ => Task.Run(
                    () => CreateBookingInNewScopeAsync(createdEvent.Id, _user.Id))));

        // Assert
        Assert.Equal(10, bookings.Select(booking => booking.Id).Distinct().Count());
        Assert.Equal(0, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
    }

    [Fact]
    public async Task GetBookingByIdAsync_DoesNotConsumeSeats()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 3));
        var created = await BookAsync(createdEvent.Id);

        // Act
        await GetAsync(created.Id);
        await GetAsync(created.Id);

        // Assert
        Assert.Equal(2, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
    }

    [Fact]
    public async Task CancelBookingAsync_Owner_CancelsAndReleasesSeat()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 2));
        var created = await BookAsync(createdEvent.Id);

        // Act
        await CancelAsync(created.Id);

        // Assert
        var stored = await GetAsync(created.Id);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);
        Assert.Equal(Now.UtcDateTime, stored.CancelledAt);
        Assert.Null(stored.ProcessedAt);
        Assert.Equal(2, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
    }

    [Fact]
    public async Task CancelBookingAsync_ConfirmedBooking_ReleasesSeat()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 2));
        var created = await BookAsync(createdEvent.Id);
        await ConfirmDirectlyAsync(created.Id);

        // Act
        await CancelAsync(created.Id);

        // Assert
        var stored = await GetAsync(created.Id);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);
        Assert.Equal(ProcessedAt, stored.ProcessedAt);
        Assert.Equal(Now.UtcDateTime, stored.CancelledAt);
        Assert.Equal(2, (await EventService.GetByIdAsync(createdEvent.Id)).AvailableSeats);
    }

    [Fact]
    public async Task CancelBookingAsync_ForeignBooking_ThrowsAccessDenied()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        var otherUser = await _app.CreateUserAsync();

        // Act
        var exception = await Assert.ThrowsAsync<BookingAccessDeniedException>(
            () => CancelAsync(created.Id, otherUser.Id));

        // Assert
        Assert.Equal(created.Id, exception.BookingId);
        Assert.Equal(BookingStatus.Pending, (await GetAsync(created.Id)).Status);
    }

    [Fact]
    public async Task CancelBookingAsync_AdminCancelsForeignBooking()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        var admin = await _app.CreateUserAsync(UserRole.Admin);

        // Act
        await CancelAsync(created.Id, admin.Id, isAdmin: true);

        // Assert
        Assert.Equal(BookingStatus.Cancelled, (await GetAsync(created.Id)).Status);
    }

    [Fact]
    public async Task CancelBookingAsync_AlreadyCancelled_ThrowsConflict()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        await CancelAsync(created.Id);

        // Act & Assert
        await Assert.ThrowsAsync<BookingAlreadyCancelledException>(
            () => CancelAsync(created.Id));
    }

    [Fact]
    public async Task CancelBookingAsync_RejectedBooking_ThrowsNotCancellable()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(TestData.NewCreateCommand());
        var created = await BookAsync(createdEvent.Id);
        await RejectDirectlyAsync(created.Id);

        // Act & Assert
        await Assert.ThrowsAsync<BookingNotCancellableException>(
            () => CancelAsync(created.Id));
    }

    [Fact]
    public async Task CancelBookingAsync_UnknownId_ThrowsNotFound()
    {
        // Arrange
        var unknownId = Guid.NewGuid();

        // Act & Assert
        await Assert.ThrowsAsync<BookingNotFoundException>(
            () => CancelAsync(unknownId));
    }

    [Fact]
    public async Task CancelBookingAsync_FreesActiveBookingSlot()
    {
        // Arrange
        var createdEvent = await EventService.CreateAsync(
            TestData.NewCreateCommand(totalSeats: 20));

        for (var i = 0; i < 10; i++)
        {
            await BookAsync(createdEvent.Id);
        }

        var firstBooking = (await GetActiveBookingsAsync(_user.Id))[0];
        await CancelAsync(firstBooking.Id);

        // Act
        var newBooking = await BookAsync(createdEvent.Id);

        // Assert
        Assert.Equal(_user.Id, newBooking.UserId);
        Assert.Equal(10, await CountActiveAsync(_user.Id));
    }

    private Task<BookingInfo> BookAsync(Guid eventId, Guid? userId = null) =>
        BookingService.CreateBookingAsync(eventId, userId ?? _user.Id);

    private Task<BookingInfo> GetAsync(
        Guid bookingId,
        Guid? requesterId = null,
        bool isAdmin = false) =>
        BookingService.GetBookingByIdAsync(
            bookingId,
            requesterId ?? _user.Id,
            isAdmin);

    private Task CancelAsync(
        Guid bookingId,
        Guid? requesterId = null,
        bool isAdmin = false) =>
        BookingService.CancelBookingAsync(
            bookingId,
            requesterId ?? _user.Id,
            isAdmin);

    private async Task ConfirmDirectlyAsync(Guid bookingId)
    {
        var context = _app.Get<AppDbContext>();
        var stored = await context.Bookings.SingleAsync(booking => booking.Id == bookingId);
        stored.Confirm(ProcessedAt);
        await context.SaveChangesAsync();
    }

    private async Task RejectDirectlyAsync(Guid bookingId)
    {
        var context = _app.Get<AppDbContext>();
        var stored = await context.Bookings.SingleAsync(booking => booking.Id == bookingId);
        stored.Reject(ProcessedAt);
        await context.SaveChangesAsync();
    }

    private async Task<int> CountActiveAsync(Guid userId)
    {
        using var scope = _app.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.Bookings.CountAsync(
            booking => booking.UserId == userId &&
                       (booking.Status == BookingStatus.Pending ||
                        booking.Status == BookingStatus.Confirmed));
    }

    private async Task<List<Booking>> GetActiveBookingsAsync(Guid userId)
    {
        using var scope = _app.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.Bookings
            .AsNoTracking()
            .Where(booking => booking.UserId == userId &&
                              (booking.Status == BookingStatus.Pending ||
                               booking.Status == BookingStatus.Confirmed))
            .OrderBy(booking => booking.CreatedAt)
            .ThenBy(booking => booking.Id)
            .ToListAsync();
    }

    private async Task<bool> TryBookAsync(Guid eventId, Guid userId)
    {
        try
        {
            await CreateBookingInNewScopeAsync(eventId, userId);
            return true;
        }
        catch (NoAvailableSeatsException)
        {
            return false;
        }
    }

    private async Task<BookingInfo> CreateBookingInNewScopeAsync(Guid eventId, Guid userId)
    {
        using var scope = _app.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        return await service.CreateBookingAsync(eventId, userId);
    }
}
