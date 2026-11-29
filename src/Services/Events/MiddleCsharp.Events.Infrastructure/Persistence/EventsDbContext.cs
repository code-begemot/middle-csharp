using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Domain.Entities;

namespace MiddleCsharp.Events.Infrastructure.Persistence;

internal sealed class EventsDbContext : DbContext
{
    public EventsDbContext(DbContextOptions<EventsDbContext> options) : base(options)
    {
    }

    public DbSet<Event> Events => Set<Event>();

    public DbSet<BookingReservation> BookingReservations => Set<BookingReservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EventsDbContext).Assembly);
    }
}
