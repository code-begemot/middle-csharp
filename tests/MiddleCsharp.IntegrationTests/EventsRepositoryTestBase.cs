using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Domain.Entities;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Events.Infrastructure.Persistence.Repositories;
using Npgsql;

namespace MiddleCsharp.IntegrationTests;

public abstract class EventsRepositoryTestBase : IAsyncLifetime
{
    protected EventsRepositoryTestBase(PostgresFixture fixture)
    {
        Fixture = fixture;
    }

    protected PostgresFixture Fixture { get; }

    internal EventsDbContext Context { get; private set; } = null!;
    internal IEventRepository Events { get; private set; } = null!;
    internal IUnitOfWork UnitOfWork { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Context = CreateContext();
        await Context.Database.EnsureDeletedAsync();
        await Context.Database.MigrateAsync();

        Events = new EventRepository(Context);
        UnitOfWork = new UnitOfWork(Context);
    }

    public async Task DisposeAsync()
    {
        await Context.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }

    internal EventsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<EventsDbContext>()
            .UseNpgsql(Fixture.EventsConnectionString)
            .Options;

        return new EventsDbContext(options);
    }

    protected async Task<Event> AddEventAsync(
        string title = "Meeting",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = 10)
    {
        var start = startAt ?? new DateTime(2025, 1, 10, 10, 0, 0);
        var evt = new Event(
            title,
            "Sprint planning",
            start,
            endAt ?? start.AddHours(1),
            totalSeats);

        await Events.AddAsync(evt);
        await UnitOfWork.SaveChangesAsync();

        return evt;
    }
}
