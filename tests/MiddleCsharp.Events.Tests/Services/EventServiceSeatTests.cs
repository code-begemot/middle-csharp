using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;
using MiddleCsharp.Events.Domain.Exceptions;

namespace MiddleCsharp.Events.Tests.Services;

public class EventServiceSeatTests : IDisposable
{
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 0, TimeSpan.Zero);

    private readonly TestApplication _app = new();

    private IEventService EventService => _app.Get<IEventService>();
    private IBookingEventHandler BookingEvents => _app.Get<IBookingEventHandler>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Create_SetsAvailableSeatsToTotalSeats()
    {
        // Act
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 5));

        // Assert
        Assert.Equal(5, created.TotalSeats);
        Assert.Equal(5, created.AvailableSeats);
        Assert.Equal(5, (await EventService.GetByIdAsync(created.Id)).AvailableSeats);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Create_NonPositiveTotalSeats_ThrowsValidationException(int totalSeats)
    {
        // Act & Assert
        await Assert.ThrowsAsync<EventValidationException>(
            () => EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: totalSeats)));
    }

    [Fact]
    public async Task Update_PreservesSeatsReservedByKafkaEvents()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand(totalSeats: 5));

        await BookingEvents.HandleConfirmedAsync(new BookingConfirmed(
            Guid.NewGuid(),
            created.Id,
            Guid.NewGuid(),
            2,
            Now.UtcDateTime));

        // Act
        await EventService.UpdateAsync(
            created.Id,
            TestData.NewUpdateCommand("Updated"));

        // Assert
        var stored = await EventService.GetByIdAsync(created.Id);
        Assert.Equal(5, stored.TotalSeats);
        Assert.Equal(3, stored.AvailableSeats);
        Assert.Equal("Updated", stored.Title);
    }

    [Fact]
    public async Task Delete_RemovesEvent()
    {
        // Arrange
        var created = await EventService.CreateAsync(TestData.NewCreateCommand());

        // Act
        await EventService.DeleteAsync(created.Id);

        // Assert
        await Assert.ThrowsAsync<EventNotFoundException>(
            () => EventService.GetByIdAsync(created.Id));
    }
}
