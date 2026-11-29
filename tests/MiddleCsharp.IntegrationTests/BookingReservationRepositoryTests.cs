using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.Exceptions;
using MiddleCsharp.Events.Domain.Entities;
using MiddleCsharp.Events.Domain.Enums;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Events.Infrastructure.Persistence.Repositories;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class BookingReservationRepositoryTests : EventsRepositoryTestBase
{
    private static readonly DateTime Now = new(2025, 1, 10, 10, 0, 5, DateTimeKind.Utc);

    public BookingReservationRepositoryTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task AddAsync_ThenGetByIdForUpdate_ReturnsStoredReservation()
    {
        // Arrange
        var created = await AddEventAsync(totalSeats: 5);
        var reservation = BookingReservation.CreateReserved(Guid.NewGuid(), created.Id, 1, Now);
        var repository = new BookingReservationRepository(Context);

        // Act
        await repository.AddAsync(reservation);
        await UnitOfWork.SaveChangesAsync();

        // Assert
        var stored = await repository.GetByIdForUpdateAsync(reservation.BookingId);
        Assert.NotNull(stored);
        Assert.Equal(created.Id, stored.EventId);
        Assert.Equal(1, stored.Seats);
        Assert.Equal(BookingReservationStatus.Reserved, stored.Status);
        Assert.Equal(Now, stored.ProcessedAt);
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_PersistsReleasedStatus()
    {
        // Arrange
        var created = await AddEventAsync(totalSeats: 5);
        var repository = new BookingReservationRepository(Context);
        await repository.AddAsync(BookingReservation.CreateReserved(Guid.NewGuid(), created.Id, 1, Now));
        await UnitOfWork.SaveChangesAsync();

        var bookingId = (await Context.BookingReservations.AsNoTracking().SingleAsync()).BookingId;

        // Act
        var stored = await repository.GetByIdForUpdateAsync(bookingId);
        Assert.NotNull(stored);
        stored.Release(Now.AddMinutes(1));
        await UnitOfWork.SaveChangesAsync();

        // Assert
        await using var context = CreateContext();
        var released = await context.BookingReservations
            .AsNoTracking()
            .SingleAsync(item => item.BookingId == bookingId);

        Assert.Equal(BookingReservationStatus.Released, released.Status);
        Assert.Equal(Now.AddMinutes(1), released.ReleasedAt);
    }

    [Fact]
    public async Task AddAsync_DuplicateBookingId_RaisesDuplicateKey()
    {
        // Arrange
        var created = await AddEventAsync(totalSeats: 5);
        var bookingId = Guid.NewGuid();
        await new BookingReservationRepository(Context)
            .AddAsync(BookingReservation.CreateReserved(bookingId, created.Id, 1, Now));
        await UnitOfWork.SaveChangesAsync();

        await using var context = CreateContext();
        var duplicateRepository = new BookingReservationRepository(context);
        await duplicateRepository.AddAsync(
            BookingReservation.CreateReserved(bookingId, created.Id, 1, Now));

        // Act & Assert
        await Assert.ThrowsAsync<DuplicateKeyException>(
            () => new UnitOfWork(context).SaveChangesAsync());
    }
}
