using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;

namespace MiddleCsharp.Events.Tests.Messaging;

public class BookingEventHandlerTests : IDisposable
{
    private static readonly DateTime Now = new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    private readonly TestApplication _app = new();

    private IEventService EventService => _app.Get<IEventService>();
    private IBookingEventHandler Handler => _app.Get<IBookingEventHandler>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task HandleConfirmed_DecrementsAvailableSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await Handler.HandleConfirmedAsync(new BookingConfirmed(
            Guid.NewGuid(),
            created.Id,
            Guid.NewGuid(),
            1,
            Now));

        // Assert
        Assert.Equal(2, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleConfirmed_RepeatedMessages_DecrementEachTime()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await Handler.HandleConfirmedAsync(Message(created.Id, 1));
        await Handler.HandleConfirmedAsync(Message(created.Id, 1));

        // Assert
        Assert.Equal(1, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleConfirmed_UnknownEvent_IsSkippedWithoutThrowing()
    {
        // Act
        await Handler.HandleConfirmedAsync(Message(Guid.NewGuid(), 1));

        // Assert
        Assert.True(true);
    }

    [Fact]
    public async Task HandleConfirmed_NoSeatsLeft_IsSkippedWithoutThrowing()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 1));
        await Handler.HandleConfirmedAsync(Message(created.Id, 1));

        // Act
        await Handler.HandleConfirmedAsync(Message(created.Id, 1));

        // Assert
        Assert.Equal(0, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task HandleConfirmed_InvalidSeatCount_IsSkipped(int seats)
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));

        // Act
        await Handler.HandleConfirmedAsync(Message(created.Id, seats));

        // Assert
        Assert.Equal(3, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_ReturnsReservedSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 3));
        await Handler.HandleConfirmedAsync(Message(created.Id, 2));

        // Act
        await Handler.HandleCancelledAsync(new BookingCancelled(
            Guid.NewGuid(),
            created.Id,
            Guid.NewGuid(),
            2,
            Now));

        // Assert
        Assert.Equal(3, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_DoesNotExceedTotalSeats()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 2));
        await Handler.HandleConfirmedAsync(Message(created.Id, 1));

        // Act
        await Handler.HandleCancelledAsync(new BookingCancelled(
            Guid.NewGuid(),
            created.Id,
            Guid.NewGuid(),
            10,
            Now));

        // Assert
        Assert.Equal(2, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Fact]
    public async Task HandleCancelled_UnknownEvent_IsSkippedWithoutThrowing()
    {
        // Act
        await Handler.HandleCancelledAsync(new BookingCancelled(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            Now));

        // Assert
        Assert.True(true);
    }

    private static BookingConfirmed Message(Guid eventId, int seats) =>
        new(Guid.NewGuid(), eventId, Guid.NewGuid(), seats, Now);
}
