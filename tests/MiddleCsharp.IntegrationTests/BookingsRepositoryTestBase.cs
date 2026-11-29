using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Infrastructure.Persistence;
using MiddleCsharp.Bookings.Infrastructure.Persistence.Repositories;
using Npgsql;

namespace MiddleCsharp.IntegrationTests;

public abstract class BookingsRepositoryTestBase : IAsyncLifetime
{
    protected BookingsRepositoryTestBase(PostgresFixture fixture)
    {
        Fixture = fixture;
    }

    protected PostgresFixture Fixture { get; }

    internal BookingsDbContext Context { get; private set; } = null!;
    internal IBookingRepository Bookings { get; private set; } = null!;
    internal IOutboxRepository Outbox { get; private set; } = null!;
    internal IUnitOfWork UnitOfWork { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Context = CreateContext();
        await Context.Database.EnsureDeletedAsync();
        await Context.Database.MigrateAsync();

        Bookings = new BookingRepository(Context);
        Outbox = new OutboxRepository(Context);
        UnitOfWork = new UnitOfWork(Context);
    }

    public async Task DisposeAsync()
    {
        await Context.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }

    internal BookingsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql(Fixture.BookingsConnectionString)
            .Options;

        return new BookingsDbContext(options);
    }

    protected async Task<Booking> AddPendingBookingAsync(
        Guid eventId,
        Guid userId,
        DateTime? createdAt = null)
    {
        var booking = Booking.CreatePending(
            eventId,
            userId,
            createdAt ?? new DateTime(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc));

        await Bookings.AddAsync(booking);
        await UnitOfWork.SaveChangesAsync();

        return booking;
    }
}
