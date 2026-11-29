using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiddleCsharp.Events.Infrastructure.Persistence;

internal sealed class EventsDbContextFactory : IDesignTimeDbContextFactory<EventsDbContext>
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5434;Database=eventsdb;Username=postgres;Password=postgres";

    public EventsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<EventsDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new EventsDbContext(options);
    }
}
