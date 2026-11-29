using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;

namespace MiddleCsharp.Events.Tests.Messaging;

public class BookingEventHandlerTests : IDisposable
{
    private static readonly DateTimeOffset FixedNow = new(2025, 1, 10, 10, 0, 5, TimeSpan.Zero);

    private readonly TestApplication _app = new(new FixedTimeProvider(FixedNow));

    private IEventService EventService => _app.Get<IEventService>();
    private IBookingEventHandler Handler => _app.Get<IBookingEventHandler>();
    private FakeBookingRejectedPublisher Publisher => _app.Publisher;

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task HandleConfirmed_DecrementsAvailableSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));

        // Assert
        Assert.Equal(2, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
        Assert.Empty(Publisher.Rejected);
    }

    [Fact]
    public async Task HandleConfirmed_RepeatedMessages_DecrementOnce()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));

        // Assert
        Assert.Equal(2, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleConfirmed_DifferentBookings_DecrementEach()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));

        // Assert
        Assert.Equal(1, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleConfirmed_UnknownEvent_RepublishesRejectionOnRedelivery()
    {
        // Arrange
        var eventId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, eventId, seats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, eventId, seats: 1));

        // Assert: the rejection is stored once, but a redelivery republishes it so a
        // failed first publish can still reach Bookings. Bookings ignores duplicates.
        Assert.Equal(2, Publisher.Rejected.Count);
        Assert.All(
            Publisher.Rejected,
            rejection =>
            {
                Assert.Equal(bookingId, rejection.BookingId);
                Assert.Equal(eventId, rejection.EventId);
            });
        Assert.Contains(
            "not found",
            Publisher.Rejected[0].Reason,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HandleConfirmed_NoSeatsLeft_PublishesRejectionAndKeepsSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        var bookingId = Guid.NewGuid();
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));

        // Assert
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);

        var rejection = Assert.Single(Publisher.Rejected);
        Assert.Equal(bookingId, rejection.BookingId);
    }

    [Fact]
    public async Task HandleConfirmed_RejectionPublishFailure_IsRetriedByRedelivery()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));
        Publisher.PublishException = new InvalidOperationException("kafka is down");
        var bookingId = Guid.NewGuid();

        // Act: the rejection is stored, but the publish failure reaches the consumer so
        // the message is retried instead of being committed with the compensation lost.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1)));

        // Assert
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
        Assert.Empty(Publisher.Rejected);

        // Act: the broker recovered and the message is redelivered.
        Publisher.PublishException = null;
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));

        // Assert: the stored rejection is republished and no seat is reserved.
        var rejection = Assert.Single(Publisher.Rejected);
        Assert.Equal(bookingId, rejection.BookingId);
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task HandleConfirmed_InvalidSeatCount_IsRejected(int seats)
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();

        // Act
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats));

        // Assert: no seats are reserved, but Bookings is compensated instead of being
        // left with a confirmation that nobody applied.
        Assert.Equal(3, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);

        var rejection = Assert.Single(Publisher.Rejected);
        Assert.Equal(bookingId, rejection.BookingId);
        Assert.Contains("invalid", rejection.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HandleCancelled_ReturnsReservedSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 2));

        // Act
        await Handler.HandleCancelledAsync(Cancelled(bookingId, created.Id, seats: 2));

        // Assert
        Assert.Equal(3, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_RepeatedMessages_ReleaseSeatsOnce()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));
        var bookingId = Guid.NewGuid();
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));

        // Act
        await Handler.HandleCancelledAsync(Cancelled(bookingId, created.Id, seats: 1));
        await Handler.HandleCancelledAsync(Cancelled(bookingId, created.Id, seats: 1));

        // Assert
        Assert.Equal(3, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_BeforeConfirmed_LateConfirmationDoesNotReserveSeats()
    {
        // Arrange: the cancellation and the confirmation travel in different topics,
        // so their order is not guaranteed.
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        var bookingId = Guid.NewGuid();

        // Act
        await Handler.HandleCancelledAsync(Cancelled(bookingId, created.Id, seats: 1));
        await Handler.HandleCancelledAsync(Cancelled(bookingId, created.Id, seats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(bookingId, created.Id, seats: 1));

        // Assert
        Assert.Equal(1, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
        Assert.Empty(Publisher.Rejected);
    }

    [Fact]
    public async Task HandleCancelled_WithoutReservation_DoesNotReleaseSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));

        // Act
        await Handler.HandleCancelledAsync(Cancelled(Guid.NewGuid(), created.Id, seats: 1));

        // Assert
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_AfterRejectedConfirmation_DoesNotReleaseSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        await Handler.HandleConfirmedAsync(Confirmed(Guid.NewGuid(), created.Id, seats: 1));

        var rejectedBookingId = Guid.NewGuid();
        await Handler.HandleConfirmedAsync(Confirmed(rejectedBookingId, created.Id, seats: 1));
        Assert.Single(Publisher.Rejected);

        // Act
        await Handler.HandleCancelledAsync(Cancelled(rejectedBookingId, created.Id, seats: 1));

        // Assert
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_UnknownEvent_IsSkippedWithoutThrowing()
    {
        // Act
        await Handler.HandleCancelledAsync(Cancelled(Guid.NewGuid(), Guid.NewGuid(), seats: 1));

        // Assert
        Assert.Empty(Publisher.Rejected);
    }

    private BookingConfirmed Confirmed(Guid bookingId, Guid eventId, int seats) =>
        new(bookingId, eventId, Guid.NewGuid(), seats, FixedNow.UtcDateTime);

    private BookingCancelled Cancelled(Guid bookingId, Guid eventId, int seats) =>
        new(bookingId, eventId, Guid.NewGuid(), seats, FixedNow.UtcDateTime);
}
