using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class EventsRepositoryTests : EventsRepositoryTestBase
{
    public EventsRepositoryTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task AddAsync_ThenGetById_ReturnsStoredEvent()
    {
        // Arrange
        var start = new DateTime(2025, 1, 10, 10, 0, 0);
        var newEvent = new Event(
            "Meeting",
            "Sprint planning",
            start,
            start.AddHours(1),
            5);

        // Act
        await Events.AddAsync(newEvent);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        var stored = await Events.GetByIdAsync(newEvent.Id);
        Assert.NotNull(stored);
        Assert.Equal("Meeting", stored.Title);
        Assert.Equal("Sprint planning", stored.Description);
        Assert.Equal(start, stored.StartAt);
        Assert.Equal(5, stored.TotalSeats);
        Assert.Equal(5, stored.AvailableSeats);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        Assert.Null(await Events.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotTrackEntity()
    {
        // Arrange
        var created = await AddEventAsync();
        var fetched = await Events.GetByIdAsync(created.Id);
        Assert.NotNull(fetched);

        // Act
        fetched.UpdateDetails("Mutated", fetched.Description, fetched.StartAt, fetched.EndAt);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var stored = await context.Events
            .AsNoTracking()
            .SingleAsync(evt => evt.Id == created.Id);
        Assert.Equal("Meeting", stored.Title);
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_PersistsChangesAndReservedSeats()
    {
        // Arrange
        var created = await AddEventAsync(totalSeats: 5);

        // Act
        var stored = await Events.GetByIdForUpdateAsync(created.Id);
        Assert.NotNull(stored);
        stored.UpdateDetails("Updated", "Updated description", stored.StartAt, stored.EndAt);
        Assert.True(stored.TryReserveSeats(2));
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var updated = await context.Events
            .AsNoTracking()
            .SingleAsync(evt => evt.Id == created.Id);
        Assert.Equal("Updated", updated.Title);
        Assert.Equal(3, updated.AvailableSeats);
    }

    [Fact]
    public async Task GetPageAsync_NoFilter_ReturnsOrderedPage()
    {
        // Arrange
        await AddEventAsync("Later", new DateTime(2025, 3, 1, 10, 0, 0));
        await AddEventAsync("Earlier", new DateTime(2025, 2, 1, 10, 0, 0));
        await AddEventAsync("Middle", new DateTime(2025, 2, 15, 10, 0, 0));

        // Act
        var result = await Events.GetPageAsync(new EventFilter(null, null, null), 1, 10);

        // Assert
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(new[] { "Earlier", "Middle", "Later" }, result.Items.Select(evt => evt.Title));
    }

    [Fact]
    public async Task GetPageAsync_FilterByTitle_IsCaseInsensitiveAndPartial()
    {
        // Arrange
        await AddEventAsync("Team Meeting");
        await AddEventAsync("team retro");
        await AddEventAsync("Conference");

        // Act
        var result = await Events.GetPageAsync(new EventFilter("TEAM", null, null), 1, 10);

        // Assert
        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, evt => Assert.Contains("team", evt.Title, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetPageAsync_FilterByFromAndTo_IncludesBoundaries()
    {
        // Arrange
        var firstStart = new DateTime(2025, 1, 10, 10, 0, 0);
        var secondStart = new DateTime(2025, 1, 12, 10, 0, 0);
        await AddEventAsync("First", firstStart, firstStart.AddHours(1));
        await AddEventAsync("Second", secondStart, secondStart.AddHours(2));

        // Act
        var result = await Events.GetPageAsync(
            new EventFilter(null, firstStart, secondStart.AddHours(2)),
            1,
            10);

        // Assert
        Assert.Equal(2, result.TotalCount);
    }

    [Fact]
    public async Task RemoveAsync_ExistingEvent_RemovesIt()
    {
        // Arrange
        var created = await AddEventAsync();

        // Act
        var removed = await Events.RemoveAsync(created.Id);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        Assert.True(removed);
        Assert.Null(await Events.GetByIdAsync(created.Id));
    }
}
