using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using MiddleCsharp.Bookings.Application.Services;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Bookings.Domain.Exceptions;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Tests.Services;

public class BookingServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTime ProcessedAt =
        new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    private readonly TestApplication _app = new(new FixedTimeProvider(Now));

    private IBookingService BookingService => _app.Get<IBookingService>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task CreateBookingAsync_ReturnsPendingBookingWithoutEventLookup()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Act
        var booking = await BookingService.CreateBookingAsync(eventId, userId);

        // Assert
        Assert.NotEqual(Guid.Empty, booking.Id);
        Assert.Equal(eventId, booking.EventId);
        Assert.Equal(userId, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(Now.UtcDateTime, booking.CreatedAt);
        Assert.Null(booking.ProcessedAt);

        Assert.Empty(_app.Publisher.Published);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task CreateBookingAsync_UnknownEvent_IsStillAccepted()
    {
        // Bookings does not know the Events database; the consumer skips a missing event.
        var booking = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(BookingStatus.Pending, booking.Status);
    }

    [Fact]
    public async Task CreateBookingAsync_EmptyEventId_ThrowsValidation()
    {
        await Assert.ThrowsAsync<BookingValidationException>(
            () => BookingService.CreateBookingAsync(Guid.Empty, Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateBookingAsync_EmptyUserId_ThrowsValidation()
    {
        await Assert.ThrowsAsync<BookingValidationException>(
            () => BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public async Task CreateBookingAsync_MultipleBookings_HaveUniqueIds()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Act
        var first = await BookingService.CreateBookingAsync(eventId, userId);
        var second = await BookingService.CreateBookingAsync(eventId, userId);

        // Assert
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, await CountActiveAsync(userId));
    }

    [Fact]
    public async Task CreateBookingAsync_ActiveBookingLimitReached_ThrowsConflict()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        for (var i = 0; i < 10; i++)
        {
            await BookingService.CreateBookingAsync(eventId, userId);
        }

        // Act
        var exception = await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => BookingService.CreateBookingAsync(eventId, userId));

        // Assert
        Assert.Equal(10, exception.Limit);
        Assert.Contains("10", exception.Message);
        Assert.Equal(10, await CountActiveAsync(userId));
    }

    [Fact]
    public async Task CreateBookingAsync_ActiveBookingLimit_IsPerUser()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var firstUser = Guid.NewGuid();
        var secondUser = Guid.NewGuid();

        for (var i = 0; i < 10; i++)
        {
            await BookingService.CreateBookingAsync(eventId, firstUser);
        }

        await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => BookingService.CreateBookingAsync(eventId, firstUser));

        // Act
        var otherBooking = await BookingService.CreateBookingAsync(eventId, secondUser);

        // Assert
        Assert.Equal(secondUser, otherBooking.UserId);
        Assert.Equal(1, await CountActiveAsync(secondUser));
        Assert.Equal(10, await CountActiveAsync(firstUser));
    }

    [Fact]
    public async Task CreateBookingAsync_LimitFromOptions_IsApplied()
    {
        // Arrange
        using var app = new TestApplication(
            new FixedTimeProvider(Now),
            maxActiveBookingsPerUser: 2);
        var service = app.Get<IBookingService>();
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.CreateBookingAsync(eventId, userId);
        await service.CreateBookingAsync(eventId, userId);

        // Act
        var exception = await Assert.ThrowsAsync<ActiveBookingLimitExceededException>(
            () => service.CreateBookingAsync(eventId, userId));

        // Assert
        Assert.Equal(2, exception.Limit);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ExistingBooking_ReturnsInfo()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var booking = await BookingService.GetBookingByIdAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        Assert.Equal(created.Id, booking.Id);
        Assert.Equal(created.EventId, booking.EventId);
        Assert.Equal(created.UserId, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ReflectsConfirmedStatus()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await _app.ConfirmDirectlyAsync(created.Id, ProcessedAt);

        // Act
        var booking = await BookingService.GetBookingByIdAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ReflectsRejectedStatus()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await _app.RejectDirectlyAsync(created.Id, ProcessedAt);

        // Act
        var booking = await BookingService.GetBookingByIdAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        Assert.Equal(BookingStatus.Rejected, booking.Status);
        Assert.Equal(ProcessedAt, booking.ProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_UnknownId_ThrowsNotFound()
    {
        var unknownId = Guid.NewGuid();

        var exception = await Assert.ThrowsAsync<BookingNotFoundException>(
            () => BookingService.GetBookingByIdAsync(unknownId, Guid.NewGuid(), isAdmin: false));

        Assert.Equal(unknownId, exception.Id);
    }

    [Fact]
    public async Task GetBookingByIdAsync_ForeignBooking_ThrowsAccessDenied()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var exception = await Assert.ThrowsAsync<BookingAccessDeniedException>(
            () => BookingService.GetBookingByIdAsync(created.Id, Guid.NewGuid(), isAdmin: false));

        // Assert
        Assert.Equal(created.Id, exception.BookingId);
    }

    [Fact]
    public async Task GetBookingByIdAsync_AdminCanReadForeignBooking()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var booking = await BookingService.GetBookingByIdAsync(
            created.Id,
            Guid.NewGuid(),
            isAdmin: true);

        // Assert
        Assert.Equal(created.Id, booking.Id);
    }

    [Fact]
    public async Task CancelBookingAsync_PendingBooking_DoesNotPublishAnything()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        // Act
        await BookingService.CancelBookingAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        var stored = await _app.GetBookingAsync(created.Id);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);
        Assert.NotNull(stored.CancelledAt);
        Assert.Empty(await _app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task CancelBookingAsync_ConfirmedBooking_QueuesBookingCancelled()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await _app.ConfirmDirectlyAsync(created.Id, ProcessedAt);

        // Act
        await BookingService.CancelBookingAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        var stored = await _app.GetBookingAsync(created.Id);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);

        var queued = Assert.Single(await _app.GetPendingOutboxAsync());
        Assert.Equal(KafkaTopics.BookingCancelled, queued.Topic);
        Assert.Equal(created.EventId.ToString(), queued.Key);
        Assert.Equal(Now.UtcDateTime, queued.CreatedAt);

        var message = JsonSerializer.Deserialize<BookingCancelled>(queued.Payload, KafkaJson.Options);
        Assert.NotNull(message);
        Assert.Equal(created.Id, message.BookingId);
        Assert.Equal(created.EventId, message.EventId);
        Assert.Equal(created.UserId, message.UserId);
        Assert.Equal(1, message.Seats);
        Assert.Equal(Now.UtcDateTime, message.CancelledAt);

        Assert.Empty(_app.Publisher.Published);
    }

    [Fact]
    public async Task CancelBookingAsync_KafkaUnavailable_StillCommitsCancellation()
    {
        // Arrange: the cancellation is committed with its outbox row; Kafka is not called
        // on the request path, so an unavailable broker cannot fail the operation.
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await _app.ConfirmDirectlyAsync(created.Id, ProcessedAt);
        _app.Publisher.PublishException = new InvalidOperationException("kafka is down");

        // Act
        await BookingService.CancelBookingAsync(
            created.Id,
            created.UserId,
            isAdmin: false);

        // Assert
        var stored = await _app.GetBookingAsync(created.Id);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);
        Assert.Single(await _app.GetPendingOutboxAsync());
        Assert.Empty(_app.Publisher.Published);
    }

    [Fact]
    public async Task CancelBookingAsync_UnknownId_ThrowsNotFound()
    {
        var unknownId = Guid.NewGuid();

        await Assert.ThrowsAsync<BookingNotFoundException>(
            () => BookingService.CancelBookingAsync(unknownId, Guid.NewGuid(), isAdmin: false));
    }

    [Fact]
    public async Task CancelBookingAsync_ForeignBooking_ThrowsAccessDenied()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());

        // Act & Assert
        await Assert.ThrowsAsync<BookingAccessDeniedException>(
            () => BookingService.CancelBookingAsync(created.Id, Guid.NewGuid(), isAdmin: false));
    }

    [Fact]
    public async Task CancelBookingAsync_AlreadyCancelled_Throws()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await BookingService.CancelBookingAsync(created.Id, created.UserId, isAdmin: false);

        // Act & Assert
        await Assert.ThrowsAsync<BookingAlreadyCancelledException>(
            () => BookingService.CancelBookingAsync(created.Id, created.UserId, isAdmin: false));
    }

    [Fact]
    public async Task CancelBookingAsync_RejectedBooking_Throws()
    {
        // Arrange
        var created = await BookingService.CreateBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        await _app.RejectDirectlyAsync(created.Id, ProcessedAt);

        // Act & Assert
        await Assert.ThrowsAsync<BookingNotCancellableException>(
            () => BookingService.CancelBookingAsync(created.Id, created.UserId, isAdmin: false));
    }

    private async Task<int> CountActiveAsync(Guid userId)
    {
        using var scope = _app.CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<MiddleCsharp.Bookings.Application.Abstractions.Persistence.IBookingRepository>();

        return await repository.CountActiveByUserAsync(userId);
    }
}
